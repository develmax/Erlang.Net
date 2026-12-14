using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Lower a pair-producing case into two independent outgoing
        // arguments. Both components must be fresh single-use bindings and
        // both branches must construct the pair unconditionally on success.
        private Action? PlanReadPairAction(Expr body, Dictionary<string, int> inputs, int live)
        {
            if (recursiveClosure is not null || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || live <= 0 || live >= FirstReservedXRegister || inputs.ContainsKey(VariableScopeNames.Wildcard)
                || inputs.Values.Any(source => source < 0 || source >= live)
                || inputs.Values.Distinct().Count() != inputs.Count || body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                        Value: Expr.Case
                        {
                            Value: Expr.Call read,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal skip],
                                Body: Expr.Tuple { Items: [Expr.Variable retained, var initial] }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable value],
                                Body: Expr.Tuple { Items: [Expr.Call change, var constructed] }
                            }
                                ]
                        }
                    },
                        Expr.Call tail
                    ]
                }
                || !DistinctBindings(left, right, value)
                || inputs.ContainsKey(left.Name) || inputs.ContainsKey(right.Name) || inputs.ContainsKey(value.Name)
                || !inputs.ContainsKey(retained.Name) || !TryFoldSourceConstant(initial, out var defaultValue)
                || tail.Arguments.Count >= FirstReservedXRegister || read.Arguments.Count >= FirstReservedXRegister
                || change.Arguments.Count >= FirstReservedXRegister || !TryResolveOrdinaryCallTarget(tail, out var module)
                || !ReferencesOnly(read, retained.Name) || !ReferencesOnly(change, retained.Name)
                || !ReferencesOnly(constructed, value.Name))
            {
                return null;
            }

            // All other arguments are literals or saved entry values.
            // Reject a duplicate result, hidden use in a constructor, or a
            // branch-local binding reaching the continuation.
            int first = -1;
            int second = -1;
            var keep = new HashSet<string> { retained.Name };
            for (int index = 0; index < tail.Arguments.Count; index++)
            {
                if (tail.Arguments[index] is not Expr.Variable argument)
                {
                    if (!AttributeLiteral.TryNormalizeConstant(tail.Arguments[index], out _))
                    {
                        return null;
                    }

                    continue;
                }

                if (argument.Name == left.Name && first < 0)
                {
                    first = index;
                }
                else if (argument.Name == right.Name && second < 0)
                {
                    second = index;
                }
                else if (argument.Name == retained.Name || !inputs.ContainsKey(argument.Name))
                {
                    return null;
                }
                else
                {
                    keep.Add(argument.Name);
                }
            }

            if (first <= 0 || second <= 0)
            {
                return null;
            }

            // The read result is used on only one edge but crosses the
            // update call. Its home is the first spare slot, before the
            // inputs that already have live intervals at allocation.
            const int resultSlot = 0;
            var homes = keep.OrderByDescending(name => inputs[name]).ToArray();
            int frame = homes.Length + 1;
            var slots = homes.Select((name, index) => (name, index)).ToDictionary(item => item.name, item => item.index + 1);
            int sourceSlot = slots[retained.Name];
            slots.Add(value.Name, resultSlot);
            var parameters = Enumerable.Repeat(string.Empty, live).ToArray();
            foreach (var (name, register) in inputs)
            {
                parameters[register] = name;
            }

            var arguments = tail.Arguments.ToArray();
            arguments[second] = constructed;
            if (ReadEntryCall(read, parameters) is not { } query
                || ReadEntryCall(change, [], [value.Name, .. homes]) is not { SavedInputs: { Count: 1 } loaded } update
                || ReadCallArgumentConstructions(arguments, first, slots) is not { Moves.Count: 0 } built
                || built.Constructions[^1].Register != second)
            {
                return null;
            }

            // The first component remains in X0 while X registers starting
            // at X1 build the second. Shared tail moves run only at the join.
            var branch = built with
            {
                Constants = [],
                Loads = []
            };
            var outgoing = new EntryCall(
                tail,
                module,
                [],
                []
            );

            return () =>
            {
                int updateEdge = Label();
                int join = Label();
                EmitGeneralFrame(live, homes.Length, frame);
                foreach (var name in homes)
                {
                    SaveOutgoingX(inputs[name], slots[name]);
                }

                EmitEntryCallArguments(query);
                var at = EmitBranchCall(read with
                {
                    Module = query.Module
                }, location);
                SaveOutgoingX(0, resultSlot);
                EmitColumnComparison(0, skip.Value, updateEdge);
                owner.EmitOrderedTailMoves([], [(second, defaultValue)], [(first, sourceSlot)]);
                JumpTo(join);

                Mark(updateEdge);
                owner.EmitOrderedTailMoves(
                    update.Moves,
                    update.Constants,
                    loaded,
                    [sourceSlot]
                );
                at = EmitBranchCall(change with
                {
                    Module = update.Module
                }, at);
                EmitCallArgumentConstructions(branch, first);

                Mark(join);
                owner.EmitOrderedTailMoves([], built.Constants, built.Loads);
                EmitPreparedFrameTail(outgoing, at, frame);
            };

            static bool ReferencesOnly(Expr expression, string name) =>
                LocalFunctionEntries.Walk(expression).OfType<Expr.Variable>().ToArray() is [var variable] && variable.Name == name;
        }
    }
}
