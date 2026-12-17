using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OutcomeGroup(
            Atom Sentinel,
            Atom Returned,
            Atom Missing,
            Atom[] Keys,
            EntryCall[] Probe,
            Atom? Checked,
            EntryCall[]? Projection,
            byte Test
        );

        private bool TryEmitProjectedSelection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Case { Value: var selector, Clauses.Count: >= 4 } choice
                }
            ] || !DistinctBindings(source, input, state) || ReadProjectionChain(selector, source.Name) is not { } classify
                || choice.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var any], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable x, Expr.Variable y, Expr.Variable z
                    ]
                    } forward
                } || !IsEffectWildcard(any) || x.Name != source.Name || y.Name != input.Name || z.Name != state.Name
                || !TryResolveOrdinaryCallTarget(forward, out var fallback))
            {
                return false;
            }

            var alternatives = new SortedDictionary<Atom, (OutcomeGroup? Group, Action? Simple)>(AtomDispatchOrder);
            OutcomeGroup? exits = null;
            foreach (Clause clause in choice.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }] }
                    || alternatives.ContainsKey(tag))
                {
                    return false;
                }
                if (ReadGroup(clause.Body) is { } plan)
                {
                    exits ??= plan;
                    if (!exits.Returned.Equals(plan.Returned) || !exits.Missing.Equals(plan.Missing))
                    {
                        return false;
                    }
                    alternatives.Add(tag, (plan, null));
                }
                else if (Simple(clause.Body) is { } emit)
                {
                    alternatives.Add(tag, (null, emit));
                }
                else
                {
                    return false;
                }
            }

            int last = alternatives.Values.ToList().FindIndex(arm => arm.Group is not null);
            if (exits is null || last < 0)
            {
                return false;
            }
            int absent = -1;
            int retained = -1;
            var ordered = new List<(Atom Key, int Target, int Check, OutcomeGroup? Group, Action? Simple)>();
            foreach (var (key, arm) in alternatives.Reverse())
            {
                int target = Label();
                int check = arm.Group?.Projection is null ? -1 : Label();
                ordered.Add((key, target, check, arm.Group, arm.Simple));
                if (ordered.Count == alternatives.Count - last)
                {
                    absent = Label();
                    retained = Label();
                }
            }
            int defaultLabel = Label();
            EmitFrameAllocation(3, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            var previous = EmitProjectionChain(classify);
            EmitAtomMatrixSelection(0, defaultLabel, ordered.AsEnumerable().Reverse().Select(a => (a.Key, a.Target)));
            for (int index = 0; index < ordered.Count; index++)
            {
                var arm = ordered[index];
                Mark(arm.Target);
                if (arm.Group is { } group)
                {
                    owner.Op(ExactNotEqualTest, LabelTag, retained);
                    owner.Operand(YRegisterTag, 1);
                    owner.LiteralOperand(group.Sentinel);
                    if (group.Projection is null)
                    {
                        owner.MoveToX0(YRegisterTag, 1);
                        EmitFrameInitialization(1, 3);
                    }
                    else
                    {
                        EmitFrameInitialization(2, 3);
                        owner.MoveToX0(YRegisterTag, 1);
                    }
                    var at = EmitProjectionChain(group.Probe, previous);
                    EmitAtomMatrixSelection(0, retained, group.Keys.Select(key =>
                        (key, key.Equals(group.Checked) ? arm.Check : absent)));
                    if (group.Projection is { } projection)
                    {
                        Mark(arm.Check);
                        owner.MoveToX0(YRegisterTag, 1);
                        EmitFrameInitialization(1, 2);
                        EmitProjectionChain(projection, at);
                        owner.Op(group.Test, LabelTag, absent);
                        owner.Operand(XRegisterTag, 0);
                        EmitStackPair(group.Returned, 0, 3);
                    }
                }
                else
                {
                    arm.Simple!();
                }
                if (index + 1 == alternatives.Count - last)
                {
                    Mark(absent);
                    owner.EmitConstant(exits.Missing, 0);
                    owner.EmitFrameReturn(3);
                    Mark(retained);
                    EmitStackPair(exits.Returned, 0, 3);
                }
            }
            Mark(defaultLabel);
            owner.EmitOrderedTailMoves([], [], [(0, 2), (1, 1), (2, 0)]);
            EmitPreparedFrameTail(new(
                forward,
                fallback,
                [],
                []
            ), previous, 3);

            return true;

            Action? Simple(Expr body)
            {
                if (body is Expr.Tuple
                    {
                        Items: [
                    Expr.Literal { Value: Atom tag }, Expr.List
                        {
                            Items: [Expr.Tuple
                            {
                                Items: [
                        Expr.Variable first, Expr.Variable second
                    ]
                            }], Tail: Expr.Variable prior
                        }
                ]
                    } && first.Name == source.Name && second.Name == input.Name && prior.Name == state.Name)
                {
                    return () =>
                    {
                        EmitOwnedRecordHeap(6 + ConsHeapWords, 0);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.Operand(YRegisterTag, 2);
                        owner.Operand(YRegisterTag, 1);
                        owner.Op(PutList, XRegisterTag, 0);
                        owner.Operand(YRegisterTag, 0);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(tag);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitFrameReturn(3);
                    };
                }
                if (body is not Expr.Call
                    {
                        Arguments: [
                    var project, Expr.Variable same, Expr.List
                        {
                            Items: [Expr.Tuple
                            {
                                Items: [
                        var fetch, Expr.Variable kept
                    ]
                            }], Tail: Expr.Variable rest
                        }
                ]
                    } call || same.Name != input.Name || kept.Name != input.Name || rest.Name != state.Name
                    || ReadProjectionChain(project, source.Name) is not { } left
                    || ReadProjectionChain(fetch, source.Name) is not { } right
                    || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return null;
                }

                return () =>
                {
                    owner.MoveToX0(YRegisterTag, 2);
                    var site = EmitProjectionChain(left);
                    owner.Op(Swap, YRegisterTag, 2);
                    owner.Operand(XRegisterTag, 0);
                    site = EmitProjectionChain(right, site);
                    EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 1);
                    owner.Op(PutList, XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                    owner.MoveRegister(
                        YRegisterTag,
                        1,
                        XRegisterTag,
                        1
                    );
                    owner.MoveToX0(YRegisterTag, 2);
                    EmitPreparedFrameTail(new(
                        call,
                        module,
                        [],
                        []
                    ), site, 3);
                };
            }

            OutcomeGroup? ReadGroup(Expr body)
            {
                Atom sentinel;
                Expr direct;
                Expr.Case test;
                if (body is Expr.Case
                    {
                        Value: Expr.Variable arg, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom value }], Body: var yes },
                        { Guard: null, Patterns: [var wildcard], Body: Expr.Case next }
                ]
                    } && arg.Name == input.Name && IsEffectWildcard(wildcard))
                {
                    sentinel = value;
                    direct = yes;
                    test = next;
                }
                else if (body is Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable condition,
                            Right: Expr.Literal { Value: Atom marker }
                        }, Body: var accepted
                    },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Case retry }
                ]
                } && condition.Name == input.Name)
                {
                    sentinel = marker;
                    direct = accepted;
                    test = retry;
                }
                else
                {
                    return null;
                }

                if (direct is not Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Variable priorResult] }
                    || priorResult.Name != state.Name || test.Clauses.Count < 3
                    || test.Clauses[^1] is not { Guard: null, Patterns: [var otherwise], Body: var fallbackBody }
                    || !IsEffectWildcard(otherwise) || !Retains(fallbackBody)
                    || ReadProjectionChain(test.Value, input.Name) is not { } probe)
                {
                    return null;
                }
                var keys = new SortedSet<Atom>(AtomDispatchOrder);
                Atom? missing = null;
                Atom? candidate = null;
                EntryCall[]? read = null;
                byte opcode = 0;
                foreach (var branch in test.Clauses.SkipLast(1))
                {
                    if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] } || !keys.Add(key))
                    {
                        return null;
                    }
                    Atom reject;
                    if (branch.Body is Expr.Literal { Value: Atom literal })
                    {
                        reject = literal;
                    }
                    else if (candidate is null && branch.Body is Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var sourceValue] } predicate,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Literal { Value: Atom absentValue }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: var keptValue
                        }
                            ]
                    } && Retains(keptValue) && owner.ResolvesErlangBif(predicate)
                          && TypeGuardOpcode(predicate) is > 0 and var testOpcode
                          && ReadProjectionChain(sourceValue, input.Name) is { } projection)
                    {
                        candidate = key;
                        reject = absentValue;
                        opcode = testOpcode;
                        read = projection;
                    }
                    else
                    {
                        return null;
                    }
                    missing ??= reject;
                    if (!missing.Equals(reject))
                    {
                        return null;
                    }
                }

                return new(
                    sentinel,
                    result,
                    missing!,
                    keys.ToArray(),
                    probe,
                    candidate,
                    read,
                    opcode
                );

                bool Retains(Expr expr) => expr is Expr.Tuple
                {
                    Items: [
                    Expr.Literal { Value: Atom key }, Expr.Variable kept
                ]
                } && key.Equals(result) && kept.Name == state.Name;
            }
        }

        private void EmitStackPair(Atom tag, int slot, int frame)
        {
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, slot);
            owner.EmitFrameReturn(frame);
        }
    }
}
