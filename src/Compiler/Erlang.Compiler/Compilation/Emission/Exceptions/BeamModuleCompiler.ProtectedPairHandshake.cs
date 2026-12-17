using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A blocking receive with no timeout can only return the result of
        // a selected body. Recursive tail calls contribute no new exit shape.
        private bool ReturnsReceiveUnion(Expr.Call call, Atom scalar, Atom tuple)
        {
            if (!HasOrdinaryClosedTryTarget(call)
                || localFunctions[(call.Function, call.Arguments.Count)] is not
                { IsInlineFailure: false, Clauses: [{ Body: Expr.Receive { Timeout: null, After: null } receive }] })
            {
                return false;
            }

            bool foundAtom = false;
            bool foundTuple = false;
            foreach (var clause in receive.Clauses)
            {
                switch (clause.Body)
                {
                    case Expr.Literal literal when literal.Value.Equals(scalar):
                        foundAtom = true;
                        break;
                    case Expr.Tuple { Items: [Expr.Literal tag, _] } when tag.Value.Equals(tuple):
                        foundTuple = true;
                        break;
                    case Expr.Call recursive when recursive.Function == call.Function
                        && recursive.Arguments.Count == call.Arguments.Count && HasOrdinaryClosedTryTarget(recursive):
                        break;
                    default:
                        return false;
                }
            }

            return foundAtom && foundTuple;
        }

        private Expr.Call? ResolveProtectedPair(Expr.Call call, string builtin)
        {
            if (call.Function == builtin && owner.ResolvesErlangBif(call))
            {
                return call with
                {
                    Module = ErlangModuleNames.Module
                };
            }

            return TryResolveOrdinaryCallTarget(call, out var module) ? call with
            {
                Module = module
            } : null;
        }

        // The two producers run before the protected call, in source order.
        // The singleton prefix is a cons, but the dynamic prefix still uses
        // ++ and can fail. Keep the subsequent handshake outside try_end.
        private bool TryEmitProtectedPairHandshake(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 0 || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Call initial,
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable name,
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Literal prefix,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Call producer,
                                        Right: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append,
                                            Left: Expr.Literal { Value: Cons { Head: var separator, Tail: Nil } },
                                            Right: Expr.Call suffix
                                        }
                                    } middle
                                } append
                            },
                    Expr.Try
                            {
                                After: null, Body: Expr.Call
                                {
                                    Arguments: [
                        Expr.Tuple { Items: [Expr.Literal kind, Expr.Variable command] }, var options]
                                } enter,
                                Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Variable saved], Body: Expr.Case
                                    {
                                        Value: Expr.Call wait,
                                        Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }],
                                            Body: Expr.Sequence
                                            {
                                                Items: [Expr.Call
                                                {
                                                    Arguments: [Expr.Literal key,
                                        Expr.Variable target]
                                                } publish,
                                        Expr.Tuple { Items: [Expr.Literal result, Expr.Variable value] }]
                                            }
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable detail]
                                            }],
                                            Body: Expr.Sequence { Items: [var failed, Expr.Literal rejected] }
                                        }]
                                    }
                                } accepted],
                                Catches: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [var any,
                            Erlang.Pattern.Variable exception, var trace]
                                        }],
                                        Body: Expr.Sequence { Items: [var caught, Expr.Literal fallback] }
                                    }]
                            }]
                        }
                    }]
                || !DistinctBindings(name, saved, detail) || !DistinctBindings(name, exception)
                || !IsEffectWildcard(any) || !IsEffectWildcard(trace)
                || !ProvesProperListAppendSuffix(prefix.Value)
                || ReadEntryCall(initial, []) is not { } first || ReadEntryCall(producer, []) is not { } second
                || ReadEntryCall(suffix, []) is not { } third
                || command.Name != name.Name || !TryFoldSourceConstant(options, out var settings)
                || ResolveProtectedPair(enter, AutoImportNames.OpenPort) is not { } open
                || ReadEntryTypeGuard(accepted, accepted.Guard) is not { Register: 0 } check
                || !MatchesVariables(wait.Arguments, saved) || !ReturnsReceiveUnion(wait, success, tag)
                || target.Name != saved.Name || value.Name != saved.Name
                || ResolveProtectedPair(publish, AutoImportNames.Register) is not { } effect
                || ReadNestedReport(failed) is not { Payload: Expr.Variable reason } problem || reason.Name != detail.Name
                || ReadNestedReport(caught) is not { Payload: Expr.Variable raised } recovery || raised.Name != exception.Name)
            {
                return false;
            }

            int scalar = Label();
            int handler = Label();
            int invalid = Label();
            EmitFrameAllocation(0, 2);
            EmitFrameInitialization(0, 2);
            EmitEntryCall(first);
            var at = CallLocation(initial, location);
            EmitEntryCall(second, at);
            at = CallLocation(producer, at);
            SaveOutgoingX(0, 1);
            EmitEntryCall(third, at);
            at = CallLocation(suffix, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(separator);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            owner.EmitArithmeticLine(middle.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix.Value, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(kind.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(settings, 1);
            var protectedLine = EmitBranchCall(open, at);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.Op(check.Opcode, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            var checkedAt = EmitBranchCall(wait, protectedLine);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitNestedReport(
                problem,
                0,
                checkedAt,
                project: 1,
                trim: 2
            );
            owner.EmitConstant(rejected.Value, 0);
            owner.EmitFrameReturn();
            Mark(scalar);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(key.Value, 0);
            EmitBranchCall(effect, checkedAt);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            EmitNestedReport(recovery, 1, protectedLine);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(invalid);
            owner.EmitLine(protectedLine);
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
