using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReturnsOnlyTuples(Expr.FunctionReference reference)
        {
            if (reference.Arity != 1 || owner.IsDeclaredNative((reference.Name, 1))
                || !localFunctions.TryGetValue((reference.Name, 1), out var validate) || ReadTupleValidator(validate) is null
                || validate.Clauses[^1].Body is not Expr.Call fail)
            {
                return false;
            }

            if (fail is { Module: null, DynamicRemote: false } && localFunctions.TryGetValue((fail.Function, 1), out var handler))
            {
                return !owner.IsDeclaredNative((handler.Name, 1)) && handler.Clauses.Count > 0
                    && handler.Clauses.All(row => row.Body is Expr.Call call && DoesNotReturn(call));
            }

            return DoesNotReturn(fail);

            bool DoesNotReturn(Expr.Call call) => owner.ResolvesErlangBif(call)
                && (call.Function, call.Arguments.Count) is (AutoImportNames.Throw or AutoImportNames.Exit, 1)
                    or (AutoImportNames.Error, 1 or 2 or 3);
        }

        private bool TryEmitProtectedTupleFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call { Arguments: [Expr.Variable id, Expr.Literal option] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable answer], Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Call { Arguments: [var message, Expr.List { Tail: null } args] } report, Expr.Call pass]
                            }
                        }],
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom kind }, var why, var trace]
                            }], Body: Expr.Case
                            {
                                Value: Expr.Call next, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                        Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Variable reason]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Call
                                        {
                                            Arguments: [
                                            var error, Expr.List { Tail: null } details]
                                        } warn,
                                            Expr.List { Items: [Expr.Variable member], Tail: Expr.Call again }]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Sequence
                                    {
                                        Items: [
                                        Expr.Call { Arguments: [var success, Expr.List { Tail: null } payload] } notice,
                                        Expr.Call resume]
                                    }
                                }]
                            }
                        }]
                    }
                },
                { Guard: null, Patterns: [var empty], Body: var nil }]
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !DistinctBindings(
                    key,
                    value,
                    tail,
                    answer
                )
                || !DistinctBindings(
                    key,
                    value,
                    tail,
                    reason
                ) || !IndependentVariables(
                    [other],
                    key,
                    value,
                    tail
                )
                || !IsWildcard(why) || !IsWildcard(trace) || key.Name != id.Name || member.Name != key.Name
                || !MatchesVariables(args.Items, key, answer) || !MatchesVariables(next.Arguments, key, value)
                || !MatchesVariables(
                    details.Items,
                    key,
                    reason,
                    value
                ) || !MatchesVariables(payload.Items, key)
                || !AttributeLiteral.TryNormalizeConstant(message, out var normal) || !AttributeLiteral.TryNormalizeConstant(error, out var failed)
                || !AttributeLiteral.TryNormalizeConstant(success, out var done) || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(report, out _) || !TryResolveOrdinaryCallTarget(next, out _)
                || !TryResolveOrdinaryCallTarget(warn, out _) || !TryResolveOrdinaryCallTarget(notice, out _)
                || !entries.TryGetValue((function.Name, 1), out int entry)
                || new[] { pass, again, resume }.Any(call => call.DynamicRemote || call.Module is not null
                    || call.Function != function.Name || !MatchesVariables(call.Arguments, tail))
                || !HasOnlyLocalCalls(
                    function,
                    1,
                    (caller, call) => caller == function
                    ? ReferenceEquals(call, pass) || ReferenceEquals(call, again) || ReferenceEquals(call, resume)
                    : call.Arguments is [Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.Map,
                        DynamicRemote: false, Arguments: [Expr.FunctionReference reference, _]
                    }] && ReturnsOnlyTuples(reference)
                ))
            {
                return false;
            }

            int handler = Label();
            int otherResult = Label();
            int propagate = Label();
            int stop = Label();
            owner.EmitNonemptyList(0, stop);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 2);
            SaveRequestField(1, 0, 1);
            SaveRequestField(1, 1, 0);
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(option.Value, 1);
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(read, location);
            owner.Op(TryEnd, YRegisterTag, 3);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
            Continue(report, normal, at);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 3);
            owner.Op(ExactEqualTest, LabelTag, propagate);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(next, at);
            owner.EmitCatchTagTest(0, rejected.Name, otherResult);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(2, 2);
            owner.EmitConstant(failed, 0);
            var previous = EmitBranchCall(warn, at);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(again, previous);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(otherResult);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 1);
            Continue(notice, done, at);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(stop);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void Continue(Expr.Call call, Term format, BeamSourceLocation previous)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(3, 1);
                owner.EmitConstant(format, 0);
                EmitBranchCall(call, previous);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, 1);
            }
        }
    }
}
