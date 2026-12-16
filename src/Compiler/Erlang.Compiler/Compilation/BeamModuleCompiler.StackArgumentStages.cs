using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StackArgumentStages(
            Expr.Call Producer,
            Expr.Call? Consumer,
            CallArgumentConstructions? Construct,
            int Destination,
            Dictionary<string, int> Saved,
            int FirstArgument
        );

        // A reduction can call a producer inside another application or inside
        // the returned product. Split only one producer out of pure operands.
        private StackArgumentStages? ReadStackArgumentStages(StackReduction plan)
        {
            if (plan.Result is not { } expression || plan.Key is not null
                || plan.Target.Arguments[3] is not Expr.Variable marker)
            {
                return null;
            }

            int first = -1;
            string? binding = null;
            Expr? bound = null;
            if (expression is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable temporary, Value: var prepare },
                        Expr.Call subsequent
                    ]
                })
            {
                if (IsWildcard(temporary) || !IsFreshReductionBinding(plan, temporary.Name)
                    || LocalFunctionEntries.Walk(prepare).OfType<Expr.Variable>().Any(read => read.Name == temporary.Name))
                {
                    return null;
                }

                expression = subsequent;
                binding = temporary.Name;
                bound = prepare;
            }

            Expr.Call? producer = null;
            bool valid = true;
            Expr.Call? consumer = null;
            IReadOnlyList<Expr> outputs;
            if (expression is Expr.Call outer)
            {
                var args = outer.Arguments.Select((argument, index) => Rewrite(argument, index)).ToArray();
                if (!valid || bound is not null)
                {
                    return null;
                }
                if (producer is null)
                {
                    return new StackArgumentStages(
                        outer with
                        {
                            Arguments = args
                        },
                        null,
                        null,
                        0,
                        [],
                        first
                    );
                }

                if (!BindActionCall(ref outer) || outer.Module is null && !HasOrdinaryClosedTryTarget(outer))
                {
                    return null;
                }

                outputs = args;
                consumer = outer with
                {
                    Arguments = args
                };
            }
            else if (expression is Expr.Tuple or Expr.RecordConstruction)
            {
                outputs = [Rewrite(expression, 0)];
            }
            else
            {
                return null;
            }

            if (!valid || producer is null || !plan.Values.Any())
            {
                return null;
            }

            var survivors = outputs.SelectMany(LocalFunctionEntries.Walk).OfType<Expr.Variable>()
                .Select(value => value.Name).ToHashSet(StringComparer.Ordinal);
            if (!survivors.Remove(marker.Name))
            {
                return null;
            }

            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var item in plan.Values.Reverse())
            {
                if (survivors.Remove(item.Name))
                {
                    saved.Add(item.Name, saved.Count + 1);
                }
            }

            if (survivors.Count != 0 || saved.Count != 0 && plan.Values.Length == 1)
            {
                return null;
            }

            if (consumer is not null && outputs is [var only] && ReferenceEquals(only, marker))
            {
                return new StackArgumentStages(
                    producer,
                    consumer,
                    null,
                    0,
                    saved,
                    -1
                );
            }

            int destination = Math.Max(0, Array.FindIndex(outputs.ToArray(), item => ReferenceEquals(item, marker)));
            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [marker.Name] = destination };
            var construct = ReadCallArgumentConstructions(
                outputs,
                -1,
                saved,
                inputs: registers
            );
            if (construct is null || construct.Constructions.Any(step => step.Register >= FirstReservedXRegister)
                || consumer is null && (construct.Moves.Count != 0 || construct.Loads.Count != 0
                    || construct.Constants.Count != 0 || construct.Constructions[^1].Register != 0))
            {
                return null;
            }

            return new StackArgumentStages(
                producer,
                consumer,
                construct,
                destination,
                saved,
                -1
            );

            Expr Rewrite(Expr item, int index)
            {
                if (item is Expr.Variable variable)
                {
                    if (variable.Name == marker.Name)
                    {
                        valid = false;
                    }
                    if (variable.Name == binding)
                    {
                        if (bound is not { } replacement)
                        {
                            valid = false;

                            return item;
                        }

                        first = index;
                        bound = null;

                        return Rewrite(replacement, index);
                    }

                    return variable;
                }

                if (item is Expr.Call nested)
                {
                    if (producer is not null || nested.DynamicRemote || nested.Arguments.Count is < 2 or >= ReductionArgumentCount)
                    {
                        valid = false;
                    }

                    producer = nested;

                    return marker;
                }

                if (item is Expr.RecordConstruction { Wildcard: null } record)
                {
                    return record with
                    {
                        Fields = record.Fields.Select(field => field with { Value = Rewrite(field.Value, index) }).ToArray()
                    };
                }
                if (item is Expr.Tuple tuple)
                {
                    return tuple with
                    {
                        Items = tuple.Items.Select(field => Rewrite(field, index)).ToArray()
                    };
                }
                if (item is Expr.List list)
                {
                    return list with
                    {
                        Items = list.Items.Select(field => Rewrite(field, index)).ToArray(),
                        Tail = list.Tail is null ? null : Rewrite(list.Tail, index)
                    };
                }
                if (!TryFoldSourceConstant(item, out _))
                {
                    valid = false;
                }

                return item;
            }
        }

        private bool IsFreshReductionBinding(StackReduction plan, string name)
        {
            if (parentFunction?.Clauses.FirstOrDefault(row => row.Body is Expr.Sequence
                {
                    Items: [.., Expr.Match { Value: Expr.Sequence { Items: [var read, _] } }, _]
                } && ReferenceEquals(read, plan.Read)) is not { } arm)
            {
                return false;
            }

            return !arm.Patterns.SelectMany(Semantics.Variables).Contains(name)
                && !Semantics.Variables(plan.Read.Pattern).Contains(name)
                && (plan.Pop is null || !Semantics.Variables(plan.Pop.Pattern).Contains(name))
                && plan.Target.Arguments[3] is Expr.Variable output && name != output.Name;
        }
    }
}
