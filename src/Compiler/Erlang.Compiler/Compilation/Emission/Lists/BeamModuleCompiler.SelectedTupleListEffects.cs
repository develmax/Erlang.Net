using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedListEffect(Expr.Call Call, Term Prefix, int[] Order);

        // The final list input can be overwritten by the growing list only
        // after its last use. Require a permutation of distinct bindings.
        private ProjectedListEffect? ReadProjectedListEffect(Expr value, Erlang.Pattern.Variable[] variables)
        {
            if (value is not Expr.Call { Arguments: [var header, Expr.List { Tail: null } list] } target
                || variables.Length < 2 || variables.Length + 2 >= FirstReservedXRegister
                || list.Items.Count != variables.Length || !DistinctBindings(variables)
                || !TryResolveOrdinaryCallTarget(target, out var module)
                || !TryFoldSourceConstant(header, out var prefix))
            {
                return null;
            }

            var remaining = variables.Select((variable, index) => (variable.Name, index))
                .ToDictionary(pair => pair.Name, pair => pair.index, StringComparer.Ordinal);
            var order = new int[variables.Length];
            for (int i = 0; i < order.Length; i++)
            {
                if (list.Items[i] is not Expr.Variable item || !remaining.Remove(item.Name, out order[i]))
                {
                    return null;
                }
            }

            return new(target with
            {
                Module = module
            }, prefix, order);
        }

        private bool TryEmitSelectedTupleListEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable argument],
                    Body: Expr.Sequence { Items: [var effect, var result] }
                }
                || ReadProjectedListEffect(effect, [key, argument]) is not { } fallback
                || !TryFoldSourceConstant(result, out var otherwise))
            {
                return false;
            }

            var actions = new SortedDictionary<Atom, (int Width, Action<List<Action>> Emit)>(MapKeyOrder);
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple input],
                        Body: Expr.Sequence { Items: [.., var call, var returned] } body
                    }
                    || input.Items.Count < 2 || input.Items.Count + 2 >= FirstReservedXRegister
                    || !IndependentVariables(input.Items) || input.Items.Any(IsWildcard)
                    || !TryFoldSourceConstant(returned, out var constant))
                {
                    return false;
                }

                var fields = input.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                Action<List<Action>>? emit = body.Items.Count switch
                {
                    2 => ReadSimpleProjectedEffect(fields, call, constant),
                    3 when body.Items[0] is Expr.Match match =>
                        ReadSplitProjectedEffect(
                            fields,
                            match,
                            call,
                            constant
                        )
                        ?? ReadJoinedProjectedEffect(
                            fields,
                            match,
                            call,
                            constant
                        ),
                    _ => null
                };
                if (emit is null || !actions.TryAdd(tag, (fields.Length, emit)))
                {
                    return false;
                }
            }

            var cold = new List<Action>();
            int other = Label();
            var targets = actions.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
            EmitAtomMatrixSelection(0, other, actions.Keys.Select(tag => (tag, targets[tag])));
            foreach (var (tag, branch) in actions.Reverse())
            {
                Mark(targets[tag]);
                EmitTupleArityGuard(1, branch.Width, other);
                branch.Emit(cold);
            }

            Mark(other);
            EmitFrameAllocation(2, 0, 2 * ConsHeapWords);
            EmitProjectedListInvocation(fallback, [0, 1]);
            owner.EmitConstant(otherwise, 0);
            owner.EmitFrameReturn();
            foreach (var block in cold)
            {
                block();
            }

            return true;
        }

        private Action<List<Action>>? ReadSimpleProjectedEffect(Erlang.Pattern.Variable[] fields, Expr call, Term result)
        {
            if (ReadProjectedListEffect(call, fields) is not { } effect)
            {
                return null;
            }

            return _ =>
            {
                EmitFrameAllocation(2, 0, fields.Length * ConsHeapWords);
                var registers = new List<int>();
                int next = 0;
                EmitEffectFields(
                    1,
                    fields.Length,
                    registers,
                    ref next
                );
                EmitProjectedListInvocation(effect, registers);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn();
            };
        }

        private Action<List<Action>>? ReadSplitProjectedEffect(
            Erlang.Pattern.Variable[] fields,
            Expr.Match match,
            Expr call,
            Term result
        )
        {
            if (match is not { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Variable source }
                || source.Name != fields[^1].Name || tuple.Items.Count == 0
                || !IndependentVariables(tuple.Items, fields) || tuple.Items.Any(IsWildcard)
                || ReadProjectedListEffect(call, [.. fields[..^1], .. tuple.Items.Cast<Erlang.Pattern.Variable>()])
                    is not { } effect)
            {
                return null;
            }

            return cold =>
            {
                int invalid = Label();
                owner.EmitTuplePart(1, fields.Length - 1, 0);
                EmitTupleArityGuard(0, tuple.Items.Count, invalid);
                EmitFrameAllocation(2, 0, effect.Order.Length * ConsHeapWords);
                var registers = new List<int>();
                int next = 2;
                EmitEffectFields(
                    1,
                    fields.Length - 1,
                    registers,
                    ref next
                );
                EmitEffectFields(
                    0,
                    tuple.Items.Count,
                    registers,
                    ref next
                );
                EmitProjectedListInvocation(effect, registers);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn();
                cold.Add(() => EmitColumnMatchFailure(
                    invalid,
                    match,
                    XRegisterTag,
                    0
                ));
            };
        }

        // Reuse the source register for the last remaining projection.
        // Earlier fields take free registers above the still-live roots.
        private void EmitEffectFields(
            int source,
            int count,
            List<int> registers,
            ref int next
        )
        {
            for (int i = 0; i < count; i++)
            {
                if (next == source)
                {
                    next++;
                }

                int target = i + 1 == count ? source : next++;
                owner.EmitTuplePart(source, i, target);
                registers.Add(target);
            }
        }

        private void EmitProjectedListInvocation(ProjectedListEffect effect, IReadOnlyList<int> registers)
        {
            int carrier = registers[effect.Order[^1]];
            EmitWindowSingleton(XRegisterTag, carrier, carrier);
            for (int i = effect.Order.Length - 2; i >= 0; i--)
            {
                // Both operands expire at this cons. Reuse the lowest
                // free register until the final call argument is ready.
                int head = registers[effect.Order[i]];
                int destination = i == 0 ? 1 : Math.Min(head, carrier);
                EmitFormatCons(
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    carrier,
                    destination
                );
                carrier = destination;
            }

            owner.EmitConstant(effect.Prefix, 0);

            EmitBranchCall(effect.Call, location);
        }

        private Action<List<Action>>? ReadJoinedProjectedEffect(
            Erlang.Pattern.Variable[] fields,
            Expr.Match match,
            Expr call,
            Term result
        )
        {
            if (match is not
                {
                    Pattern: Erlang.Pattern.Variable joined,
                    Value: Expr.Case { Value: Expr.Variable source, Clauses.Count: >= 2 } decision
                }
                || !DistinctBindings([.. fields, joined]) || source.Name != fields[^1].Name
                || call is not Expr.Call { Arguments: [var message, Expr.List { Tail: null, Items: [.., var last] } list] } sink
                || !MatchesVariables(list.Items.SkipLast(1).ToArray(), fields[..^1])
                || ReadProjectionChain(last, joined.Name) is not { } chain
                || !TryResolveOrdinaryCallTarget(sink, out var module) || !TryFoldSourceConstant(message, out var prefix))
            {
                return null;
            }

            var arms = new SortedDictionary<int, ProjectedListEffect>();
            foreach (var row in decision.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple] }
                    || !IndependentVariables(tuple.Items, [.. fields, joined])
                    || ReadProjectedListEffect(row.Body, tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray()) is not { } effect
                    || !arms.TryAdd(tuple.Items.Count, effect))
                {
                    return null;
                }
            }

            return cold =>
            {
                // The saved prefix is needed only after the case join.
                int slots = fields.Length - 1;
                EmitFrameAllocation(2, slots);
                for (int i = 0; i < slots; i++)
                {
                    EmitRangeProjection(1, i, slots - i - 1);
                }

                owner.EmitTuplePart(1, slots, 0);
                int invalid = Label();
                int complete = Label();
                var labels = arms.Keys.Reverse().ToDictionary(width => width, _ => Label());
                owner.EmitTupleArityDispatch(invalid, arms.Keys.Select(width => (width, labels[width])).ToArray());
                int remaining = arms.Count;
                foreach (var (width, action) in arms.Reverse())
                {
                    Mark(labels[width]);
                    EmitOwnedRecordHeap(width * ConsHeapWords, 1);
                    var registers = new List<int>();
                    int next = 1;
                    EmitEffectFields(
                        0,
                        width,
                        registers,
                        ref next
                    );
                    EmitProjectedListInvocation(action, registers);
                    if (--remaining > 0)
                    {
                        JumpTo(complete);
                    }
                }

                Mark(complete);
                var at = EmitProjectionChain(chain);
                EmitOwnedRecordHeap(fields.Length * ConsHeapWords, 1);
                EmitWindowSingleton(XRegisterTag, 0, 0);
                for (int slot = 0; slot < slots; slot++)
                {
                    EmitFormatCons(
                        YRegisterTag,
                        slot,
                        XRegisterTag,
                        0,
                        slot + 1 == slots ? 1 : 0
                    );
                }

                EmitRangeTrim(slots, 0);
                owner.EmitConstant(prefix, 0);
                EmitBranchCall(sink with
                {
                    Module = module
                }, at);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn();
                cold.Add(() => EmitBinaryCaseFailure(decision, invalid, 0));
            };
        }
    }
}
