using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Atom? ReadAppliedMember(Expr.Call call, Erlang.Pattern.Variable receiver, params Erlang.Pattern.Variable[] parameters) =>
            ReadFixedApply(call) is (Expr.Variable target, Expr.Literal { Value: Atom member }, var items)
            && target.Name == receiver.Name && MatchesVariables(items, parameters) ? member : null;

        private void EmitAppliedTail(Expr.Call call, int arity, int frame)
        {
            owner.EmitCallLine(call, location);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, arity);
            owner.Operand(BeamWire.UnsignedTag, frame);
        }

        // One path obtains a receiver from the tagged input. Its arguments
        // stay live through all tests. Only the lookup path spills them.
        private bool TryEmitSelectedReceiver(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [AliasPattern alias, ..], Guard: var first, Body: Expr.Call direct } row,
                {
                    Patterns: [Erlang.Pattern.Variable input, ..], Guard: var guard, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable handle] } lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable found
                            ]
                            }], Body: Expr.Call selected
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable returned }
                        ]
                    }
                } ordinary
            ] || !TryReadPatternAlias(alias, out var whole, out var pattern)
                || pattern is not Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable receiver, var any
                ]
                } || !IsEffectWildcard(any) || !IsUnaryBif(first, AutoImportNames.IsAtom, receiver)
                || ReadFixedApply(direct) is not (Expr.Variable target, Expr.Literal { Value: Atom method }, var items)
                || receiver.Name != target.Name || !HasUnconditionalParameters(ordinary) || input.Name != handle.Name
                || !TryResolveOrdinaryCallTarget(lookup, out _) || other.Name != returned.Name
                || guard is not null && !IsUnaryBif(guard, AutoImportNames.IsPort, input))
            {
                return false;
            }

            int arity = function.Arity;
            var passed = row.Patterns.Skip(1).OfType<Erlang.Pattern.Variable>().Prepend(whole).ToArray();
            var plain = ordinary.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (passed.Length != arity || !DistinctBindings([.. passed, receiver])
                || !DistinctBindings([.. plain, found]) || !DistinctBindings([.. plain, other])
                || !MatchesVariables(items.Take(arity).ToArray(), passed))
            {
                return false;
            }

            Term? suffix = null;
            if (items.Count != arity)
            {
                if (items.Count != arity + 1 || !TryFoldSourceConstant(items[^1], out var extra))
                {
                    return false;
                }

                suffix = extra;
            }

            var member = ReadAppliedMember(selected, found, plain);
            if (member is null && (!TryResolveOrdinaryCallTarget(selected, out _) || !MatchesVariables(selected.Arguments, plain)))
            {
                return false;
            }

            int next = Label();
            int done = Label();
            owner.EmitRecordTest(
                next,
                XRegisterTag,
                0,
                tag,
                3
            );
            owner.EmitTuplePart(0, 1, arity);
            EmitProjectionTest(IsAtom, arity, next);
            EmitFrameAllocation(arity + 1, 0);
            if (suffix is not null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    arity,
                    XRegisterTag,
                    arity + 1
                );
            }

            owner.EmitConstant(method, items.Count + 1);
            if (suffix is not null)
            {
                owner.EmitConstant(suffix, arity);
            }

            EmitAppliedTail(direct, items.Count, 0);
            Mark(next);
            if (guard is not null)
            {
                EmitProjectionTest(IsPort, 0, failure);
            }

            EmitFrameAllocation(arity, arity);
            for (int i = arity - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, arity - 1 - i);
            }

            var previous = EmitBranchCall(lookup, location);
            owner.EmitRecordTest(
                done,
                XRegisterTag,
                0,
                success,
                2
            );
            int remaining = arity - 1;
            if (member is not null)
            {
                owner.EmitTuplePart(0, 1, 0);
                for (; remaining >= 2; remaining--)
                {
                    ReloadOutgoingY(arity - 1 - remaining, remaining);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    arity
                );
            }

            for (int i = remaining; i > 0; i--)
            {
                ReloadOutgoingY(arity - 1 - i, i);
            }

            if (member is not null)
            {
                owner.EmitConstant(member, arity + 1);
                ReloadOutgoingY(arity - 1, 0);
                EmitAppliedTail(selected, arity, arity);
            }
            else
            {
                ReloadOutgoingY(arity - 1, 0);
                EmitBranchTail(selected, arity, previous);
            }

            Mark(done);
            owner.EmitFrameReturn(arity);

            return true;
        }
    }
}
