using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedOptionTry(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [{ Patterns: [var parameter], Guard: var guard, Body: var body }])
            {
                return false;
            }

            if (guard is null && parameter is Erlang.Pattern.Variable input && body is Expr.Try
                {
                    Body: Expr.Call query, After: null, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable value] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                    {
                                        Arguments: [
                                Expr.Variable source, var left, var right]
                                    } prepare
                                },
                            Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable arg] } use,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom outer },
                                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, Erlang.Pattern.Variable payload] }]
                                        }],
                                        Body: Expr.Variable unwrapped
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable retained], Body: Expr.Variable same }]
                                }]
                            }
                        }],
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom kind },
                        Erlang.Pattern.Variable reason, var stack]
                            }], Body: Expr.Variable error
                        }]
                } protectedCall
                && DistinctBindings(
                    input,
                    value,
                    result,
                    payload
                ) && DistinctBindings(
                    input,
                    value,
                    result,
                    retained
                )
                && DistinctBindings(input, reason) && IsWildcard(stack) && error.Name == reason.Name
                && MatchesVariables(query.Arguments, input) && source.Name == value.Name && arg.Name == result.Name
                && payload.Name == unwrapped.Name && same.Name == retained.Name
                && AttributeLiteral.TryNormalizeConstant(left, out var a) && AttributeLiteral.TryNormalizeConstant(right, out var b)
                && new[] { query, prepare, use }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
            {
                int keep = Label();
                int handler = Label();
                int propagate = Label();
                int bad = Label();
                EmitFrameAllocation(1, 1);
                var at = Protect(
                    query,
                    0,
                    handler,
                    location
                );
                owner.EmitCatchTagTest(0, ok.Name, bad);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitConstant(b, 2);
                owner.EmitConstant(a, 1);
                var next = EmitBranchCall(prepare, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(key.Value, 0);
                EmitBranchCall(use, next);
                owner.EmitCatchTagTest(0, outer.Name, keep);
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitCatchTagTest(1, inner.Name, keep);
                owner.EmitTuplePart(1, 1, 0);
                owner.EmitFrameReturn(1);
                Mark(keep);
                owner.EmitFrameReturn(1);
                CatchClass(
                    handler,
                    0,
                    kind,
                    propagate
                );
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitFrameReturn(1);
                Reject(propagate, bad, protectedCall);

                return true;
            }

            if (parameter is not AliasPattern alias || !TryReadPatternAlias(alias, out var list, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } ignored } || !IsWildcard(ignored)
                || !IsUnaryBif(guard, AutoImportNames.IsTuple, head)
                || body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal option, Expr.Variable root] } read, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Call direct },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable selected], Body: Expr.Try
                        {
                            Body: Expr.Call load, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom found },
                                Erlang.Pattern.List { Items: [Erlang.Pattern.Variable element], Tail: null }]
                                }], Body: Expr.Call apply
                            }],
                            Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom category },
                                var why, var trace]
                                    }], Body: var reject
                                }]
                        } attempt
                    }]
                }
                || !DistinctBindings(
                    list,
                    head,
                    selected,
                    element
                ) || root.Name != list.Name
                || !IsWildcard(why) || !IsWildcard(trace) || ReadNestedRaise(reject, selected) is not { } raised
                || !MatchesVariables(load.Arguments, selected) || !MatchesVariables(direct.Arguments, list)
                || !MatchesVariables(apply.Arguments, element)
                || new[] { read, direct, load, apply }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int consult = Label();
            int caught = Label();
            int resume = Label();
            int mismatch = Label();
            owner.EmitNonemptyList(0, failure);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitBranchFrame(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(option.Value, 0);
            var previous = EmitBranchCall(read, location);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(0, absent.Name, consult);
            ReloadOutgoingY(1, 0);
            EmitBranchTail(direct, 2, previous);
            Mark(consult);
            previous = Protect(
                load,
                1,
                caught,
                previous
            );
            owner.EmitCatchTagTest(0, found.Name, mismatch);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, mismatch);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, mismatch);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchTail(apply, 2, previous);
            CatchClass(
                caught,
                1,
                category,
                resume
            );
            EmitOwnedRecordHeap(6, 0);
            EmitNestedRaise(
                raised,
                2,
                previous,
                YRegisterTag
            );
            Reject(resume, mismatch, attempt);

            return true;

            BeamSourceLocation Protect(
                Expr.Call call,
                int slot,
                int label,
                BeamSourceLocation at
            )
            {
                owner.Op(TryEnter, YRegisterTag, slot);
                owner.Operand(LabelTag, label);
                var source = EmitBranchCall(call, at);
                owner.Op(TryEnd, YRegisterTag, slot);

                return source;
            }

            void CatchClass(
                int label,
                int slot,
                Atom atom,
                int failed
            )
            {
                Mark(label);
                owner.Op(TryCase, YRegisterTag, slot);
                owner.Op(ExactEqualTest, LabelTag, failed);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(atom);
            }

            void Reject(int label, int invalid, Expr.Try expression)
            {
                Mark(label);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                Mark(invalid);
                if (expression.SourceLine != 0)
                {
                    owner.EmitLine(new(expression.PreprocessorFile ?? location.File, expression.SourceLine));
                }

                owner.Op(TryCaseEnd, XRegisterTag, 0);
            }
        }
    }
}
