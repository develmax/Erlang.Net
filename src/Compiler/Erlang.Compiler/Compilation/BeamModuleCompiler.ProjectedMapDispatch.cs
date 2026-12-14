using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The single incoming cons holds the tuple across a call.
        // Validate the tuple once and defer all later field projections
        // until after the map lookup. A failed lookup keeps X0 for badmap.
        private bool TryEmitProjectedMapDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable unused,
                        Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Variable choice, Erlang.Pattern.Variable a,
                            Erlang.Pattern.Variable b, Erlang.Pattern.Variable property]
                            }], Tail: { } rest
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call
                                {
                                    Arguments: [var key, Expr.Variable source, var initial]
                                } query
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable detail, Value: Expr.Call
                                {
                                    Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                                    Arguments: [var index, Expr.Variable map, var alternative]
                                }
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                                {
                                    Value: Expr.Variable selected, Clauses: [.., { Guard: null, Patterns: [var fallback], Body: var missing }] clauses
                                }
                            },
                        Expr.Call { Arguments: [Expr.Variable value, ..] } finish]
                        }
                    }]
                || !IsWildcard(rest) || !IsWildcard(fallback) || clauses.Count < 3
                || !DistinctBindings(
                    choice,
                    a,
                    b,
                    property,
                    saved,
                    detail,
                    result
                )
                || !IsWildcard(unused) && !DistinctBindings(
                    unused,
                    choice,
                    a,
                    b,
                    property,
                    saved,
                    detail,
                    result
                )
                || property.Name != source.Name || map.Name != saved.Name || selected.Name != choice.Name
                || result.Name != value.Name || !BindColumnCall(ref query)
                || !TryFoldSourceConstant(key, out var probe) || !TryFoldSourceConstant(initial, out var seed)
                || !TryFoldSourceConstant(index, out var lookup) || !TryFoldSourceConstant(alternative, out var defaultValue)
                || !TryFoldSourceConstant(missing, out var other) || !HasOrdinaryClosedTryTarget(finish)
                || finish.Arguments.Count >= FirstReservedXRegister
                || ReadConstantArguments(finish.Arguments.Skip(1)) is not { } constants)
            {
                return false;
            }

            var actions = new SortedDictionary<Atom, Expr.Call>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var arm in clauses.SkipLast(1))
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }], Body: Expr.Call call }
                    || !MatchesVariables(call.Arguments, a, b) && !MatchesVariables(
                        call.Arguments,
                        a,
                        b,
                        detail
                    )
                    || !HasOrdinaryClosedTryTarget(call) || !actions.TryAdd(tag, call))
                {
                    return false;
                }
            }

            EmitProjectionTest(IsNonemptyList, 1, failure);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitTupleArityGuard(2, 4, failure);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitTuplePart(2, 3, 1);
            owner.EmitConstant(seed, 2);
            owner.EmitConstant(probe, 0);
            var at = EmitBranchCall(query, location);
            int invalid = Label();
            EmitProjectionTest(IsMap, 0, invalid);
            EmitKnownMapDefault(
                XRegisterTag,
                0,
                0,
                lookup,
                defaultValue
            );
            for (int field = 0; field < 3; field++)
            {
                owner.EmitTuplePart(
                    0,
                    field,
                    field + 1,
                    YRegisterTag
                );
            }

            var scheduled = actions.Reverse().Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            int absent = Label();
            int join = Label();
            owner.EmitMembershipSelect(1, absent, scheduled.Reverse().Select(item => ((Term)item.Key, item.Entry)));
            foreach (var (_, call, entry) in scheduled)
            {
                Mark(entry);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                if (call.Arguments.Count == 3)
                {
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                }

                owner.EmitSlotKills([0]);
                if (call.Arguments.Count == 2)
                {
                    owner.MoveToX0(XRegisterTag, 2);
                }

                EmitBranchCall(call, at);
                JumpTo(join);
            }

            Mark(absent);
            owner.EmitConstant(other, 0);
            Mark(join);
            for (int i = constants.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(constants[i], i + 1);
            }

            EmitProtectedProjectionTail(finish, 1, at);
            Mark(invalid);
            EmitIndexedBadMap(0, 1, default);

            return true;
        }
    }
}
