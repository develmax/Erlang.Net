using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Eliminate fresh value bindings introduced by expansion of local
        // functions. Only total single-use operands can move to their use site.
        // Checked matches, calls and aliases that escape their expression stay
        // in the regular reduction planner.
        private StackReduction? ReadExpandedStackBindings(StackReduction plan)
        {
            if (plan.Key is not null || plan.Result is not { } expression
                || !LocalFunctionEntries.Walk(expression).Any(node => node is Expr.Sequence))
            {
                return null;
            }

            var arguments = plan.Values.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
            var bindings = new Dictionary<string, Expr>(StringComparer.Ordinal);
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            bool valid = true;
            Expr rewritten = Expand(expression);

            return valid && bindings.Count == 0 && assigned.Count != 0 ? plan with
            {
                Result = rewritten
            } : null;

            Expr Expand(Expr value)
            {
                switch (value)
                {
                    case Expr.Variable variable:
                        if (bindings.Remove(variable.Name, out var replacement))
                        {
                            return replacement;
                        }

                        valid &= arguments.Contains(variable.Name);

                        return variable;
                    case Expr.Block block:
                        return Expand(block.Body);
                    case Expr.Sequence { Items.Count: > 1 } sequence:
                        foreach (var operand in sequence.Items.SkipLast(1))
                        {
                            if (operand is not Expr.Match { Pattern: Erlang.Pattern.Variable name } match
                                || IsWildcard(name) || !assigned.Add(name.Name) || !IsFreshReductionBinding(plan, name.Name))
                            {
                                valid = false;

                                return value;
                            }

                            Expr source = Expand(match.Value);
                            if (!Total(source))
                            {
                                valid = false;

                                return value;
                            }

                            bindings.Add(name.Name, source);
                        }

                        return Expand(sequence.Items[^1]);
                    case Expr.Call { DynamicRemote: false } call:
                        return call with
                        {
                            Arguments = call.Arguments.Select(Expand).ToArray()
                        };
                    case Expr.Tuple tuple:
                        return tuple with
                        {
                            Items = tuple.Items.Select(Expand).ToArray()
                        };
                    case Expr.List list:
                        return list with
                        {
                            Items = list.Items.Select(Expand).ToArray(),
                            Tail = list.Tail is null ? null : Expand(list.Tail)
                        };
                    case Expr.RecordConstruction { Wildcard: null } record:
                        return record with
                        {
                            Fields = record.Fields.Select(field => field with { Value = Expand(field.Value) }).ToArray()
                        };
                    default:
                        valid &= TryFoldSourceConstant(value, out _);

                        return value;
                }
            }

            bool Total(Expr value) => value switch
            {
                Expr.Variable variable => arguments.Contains(variable.Name),
                Expr.Tuple tuple => tuple.Items.All(Total),
                Expr.List list => list.Items.All(Total) && (list.Tail is null || Total(list.Tail)),
                Expr.RecordConstruction { Wildcard: null } record => RecordExpressions.Create(record).Items.All(Total),
                _ => TryFoldSourceConstant(value, out _)
            };
        }
    }
}
