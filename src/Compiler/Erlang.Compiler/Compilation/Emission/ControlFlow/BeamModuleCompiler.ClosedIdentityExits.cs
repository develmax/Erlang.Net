using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitClosedIdentityAlternatives(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Literal { Value: Atom x }], Body: var first },
                { Guard: null, Patterns: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d, Erlang.Pattern.Literal { Value: Atom y }], Body: var second }]
                || !DistinctBindings(a, b) || !DistinctBindings(c, d)
                || ReadIdentityAlternative(first, a, b) is not { } left
                || ReadIdentityAlternative(second, c, d) is not { } right
                || !HasRestrictedAtomColumn(
                    function,
                    2,
                    x,
                    y
                ))
            {
                return false;
            }

            if (CompareAtoms(x, y) < 0)
            {
                (left, right) = (right, left);
                x = y;
            }

            // Allocate the alternative after the first body's private exit.
            int keep = Label();
            int other = Label();
            int otherKeep = Label();
            owner.EmitAtomTest(2, x.Name, other);
            left(keep);
            Mark(other);
            right(otherKeep);

            return true;
        }

        private Action<int>? ReadIdentityAlternative(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable retained
        )
        {
            if (body is Expr.Sequence
                {
                    Items: [Expr.Call effect, Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Call prepare, Expr.Variable original] } lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable same]
                            }],
                            Body: Expr.Tuple { Items: [var replacement, Expr.Variable result] }
                        },
                        var miss]
                    }]
                }
                && MatchesVariables(effect.Arguments, retained) && MatchesVariables(prepare.Arguments, input, retained)
                && original.Name == retained.Name && same.Name == retained.Name && result.Name == retained.Name
                && HasFreshIdentityExit(miss, input, retained)
                && TryResolveOrdinaryCallTarget(effect, out var effectTarget)
                && TryResolveOrdinaryCallTarget(prepare, out var prepareTarget)
                && TryResolveOrdinaryCallTarget(lookup, out var lookupTarget)
                && TryFoldSourceConstant(replacement, out var output))
            {
                return keep =>
                {
                    EmitBranchFrame(2, 0);
                    owner.MoveToX0(XRegisterTag, 1);
                    var at = EmitBranchCall(effect with
                    {
                        Module = effectTarget
                    }, location);
                    ReloadOutgoingY(0, 1);
                    ReloadOutgoingY(1, 0);
                    owner.EmitSlotKills([1]);
                    at = EmitBranchCall(prepare with
                    {
                        Module = prepareTarget
                    }, at);
                    ReloadOutgoingY(0, 1);
                    EmitBranchCall(lookup with
                    {
                        Module = lookupTarget
                    }, at);
                    EmitDetailRecordTest(
                        0,
                        2,
                        tag,
                        keep
                    );
                    owner.EmitTuplePart(0, 1, 1);
                    owner.Op(ExactEqualTest, LabelTag, keep);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(YRegisterTag, 0);
                    EmitRetainedConstantPair(output, 2);
                    Mark(keep);
                    owner.EmitFrameReturn(2);
                };
            }

            return ReadPreparedIdentityAlternative(body, input, retained);
        }

        private void EmitRetainedConstantPair(Term key, int frame)
        {
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private Action<int>? ReadPreparedIdentityAlternative(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable retained
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable joined, Value: Expr.Binary
                        { Operator: ErlangOperators.Append, Left: Expr.Call left, Right: Expr.Call { Arguments: [] } right } append
                    },
                Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call prepare },
                Expr.Case
                    {
                        Value: Expr.Call inspect,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Call { Arguments.Count: >= 2 } action,
                                Expr.Tuple { Items: [var replacement, Expr.Variable result] }]
                            }
                        },
                        var miss]
                    }]
                }
                || !DistinctBindings(
                    input,
                    retained,
                    joined,
                    value,
                    payload
                )
                || !HasFreshIdentityExit(
                    miss,
                    input,
                    retained,
                    joined,
                    value
                )
                || !MatchesVariables(left.Arguments, retained) || !MatchesVariables(prepare.Arguments, input, joined)
                || !MatchesVariables(inspect.Arguments, value) || result.Name != retained.Name
                || !TryResolveOrdinaryCallTarget(left, out var leftTarget)
                || !TryResolveOrdinaryCallTarget(right, out var rightTarget)
                || !TryResolveOrdinaryCallTarget(prepare, out var prepareTarget)
                || !TryResolveOrdinaryCallTarget(inspect, out var inspectTarget)
                || !TryFoldSourceConstant(replacement, out var output)
                || ReadColumnList(action, action.Arguments.Count - 1, 3) is not { } notify
                || !MatchesVariables(
                    notify.Values,
                    retained,
                    value,
                    payload
                ))
            {
                return null;
            }

            return keep =>
            {
                EmitBranchFrame(2, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(left with
                {
                    Module = leftTarget
                }, location);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(right with
                {
                    Module = rightTarget
                }, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0]);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(2, 0);
                owner.EmitSlotKills([2]);
                at = EmitBranchCall(prepare with
                {
                    Module = prepareTarget
                }, at);
                SaveOutgoingX(0, 2);
                at = EmitBranchCall(inspect with
                {
                    Module = inspectTarget
                }, at);
                EmitDetailRecordTest(
                    0,
                    2,
                    tag,
                    keep
                );
                EmitOwnedRecordHeap(2 * notify.Values.Count, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, notify.Prefix.Length);
                for (int i = notify.Prefix.Length - 1; i > 0; --i)
                {
                    owner.EmitConstant(notify.Prefix[i], i);
                }

                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 1);
                owner.EmitConstant(notify.Prefix[0], 0);
                EmitBranchCall(notify.Call, at);
                EmitRetainedConstantPair(output, 1);
                Mark(keep);
                owner.EmitFrameReturn(3);
            };
        }
    }
}
