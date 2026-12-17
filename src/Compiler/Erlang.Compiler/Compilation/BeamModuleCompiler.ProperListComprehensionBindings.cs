namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private bool HasProperListBinding(Clause clause, Expr.ListComprehension comprehension, string name) =>
        HasDominatingListBinding(
            clause,
            comprehension,
            name,
            IsProperListValue,
            completedLength: ProvesLengthOnReturn
        );

    private bool ProvesLengthOnReturn(Expr expression, string name)
    {
        if (expression is Expr.Call
            {
                DynamicRemote: false, Function: AutoImportNames.Length, Arguments: [Expr.Variable input]
            } measure && input.Name == name && ResolvesErlangBif(measure))
        {
            return true;
        }

        // Only walk strict operands. A completed call implies that all its
        // arguments completed, unlike short-circuit tests and caught exits.
        return expression switch
        {
            Expr.Match match => ProvesLengthOnReturn(match.Value, name),
            Expr.Call { DynamicRemote: false } call => call.Arguments.Any(arg => ProvesLengthOnReturn(arg, name)),
            Expr.Tuple tuple => tuple.Items.Any(item => ProvesLengthOnReturn(item, name)),
            Expr.List list => list.Items.Any(item => ProvesLengthOnReturn(item, name)),
            _ => false
        };
    }

    private static bool HasDominatingListBinding(
        Clause clause,
        Expr.ListComprehension comprehension,
        string name,
        Func<Expr, HashSet<string>, bool> accepts,
        bool walkAppendConsumer = false,
        Func<Expr, string, bool>? completedLength = null
    )
    {
        return name != VariableScopeNames.Wildcard && Visit(clause.Body, new HashSet<string>(StringComparer.Ordinal)) == true;

        bool? Visit(Expr expression, HashSet<string> inherited)
        {
            if (ReferenceEquals(expression, comprehension))
            {
                return inherited.Contains(name);
            }

            switch (expression)
            {
                case Expr.Sequence sequence:
                    // The target inherits only the facts established on its own path.
                    var proper = new HashSet<string>(inherited, StringComparer.Ordinal);
                    foreach (Expr item in sequence.Items)
                    {
                        if (Visit(item, proper) is bool result)
                        {
                            return result;
                        }

                        if (completedLength?.Invoke(item, name) == true)
                        {
                            proper.Add(name);
                        }

                        if (item is Expr.Match { Pattern: Pattern.Variable bound, Value: var value }
                            && bound.Name != VariableScopeNames.Wildcard && accepts(value, proper))
                        {
                            // A match against a bound name also establishes the type on success.
                            proper.Add(bound.Name);
                        }
                    }

                    break;
                case Expr.Match match:
                    return Visit(match.Value, inherited);
                case Expr.Case decision:
                    if (Visit(decision.Value, inherited) is bool selectorResult)
                    {
                        return selectorResult;
                    }

                    // Case patterns check existing bindings. Each arm has its own
                    // assignments, and nothing from an arm is joined here.
                    foreach (Clause arm in decision.Clauses)
                    {
                        if (Visit(arm.Body, inherited) is bool armResult)
                        {
                            return armResult;
                        }
                    }

                    break;
                case Expr.If conditional when completedLength is not null:
                    // The success edge of length/1 refines its input on every
                    // dominated path. A failed guard can enter the next arm,
                    // so only carry facts established before this decision.
                    foreach (var arm in conditional.Clauses)
                    {
                        if (Visit(arm.Body, inherited) is bool result)
                        {
                            return result;
                        }
                    }

                    break;
                case Expr.Try attempt when completedLength is not null:
                    // Keep the protected expression and every success arm
                    // independent. No facts escape into catch or after.
                    if (Visit(attempt.Body, inherited) is bool protectedResult)
                    {
                        return protectedResult;
                    }

                    foreach (var arm in attempt.Clauses)
                    {
                        if (Visit(arm.Body, inherited) is bool success)
                        {
                            return success;
                        }
                    }

                    break;
                case Expr.RecordUpdate update when completedLength is not null:
                    foreach (var field in update.Fields)
                    {
                        if (Visit(field.Value, inherited) is bool fieldResult)
                        {
                            return fieldResult;
                        }
                    }

                    break;
                case Expr.Tuple tuple:
                    // Siblings can never invalidate a previously bound Erlang
                    // variable. Do not transfer any facts between operands.
                    foreach (var item in tuple.Items)
                    {
                        if (Visit(item, inherited) is bool tupleResult)
                        {
                            return tupleResult;
                        }
                    }

                    break;
                case Expr.Block block:
                    return Visit(block.Body, inherited);
                case Expr.Call { DynamicRemote: false } call when completedLength is not null:
                    // Inherit facts at entry. Do not rely on any particular
                    // operand order or transfer evidence between siblings.
                    foreach (var argument in call.Arguments)
                    {
                        if (Visit(argument, inherited) is bool result)
                        {
                            return result;
                        }
                    }

                    break;
                case Expr.Call { DynamicRemote: false, Arguments: [var argument] } when walkAppendConsumer:
                    return Visit(argument, inherited);
                case Expr.Binary { Operator: ErlangOperators.Append } append when walkAppendConsumer:
                    return Visit(append.Left, inherited) ?? Visit(append.Right, inherited);
                case Expr.List list when walkAppendConsumer || completedLength is not null:
                    foreach (var element in list.Items)
                    {
                        if (Visit(element, inherited) is bool resultList)
                        {
                            return resultList;
                        }
                    }

                    if (completedLength is not null && list.Tail is { } tail)
                    {
                        return Visit(tail, inherited);
                    }

                    break;
            }

            return null;
        }

    }

    private static bool IsProperListValue(Expr value, HashSet<string> proper) => value switch
    {
        Expr.Literal { Value: Nil } => true,
        Expr.Variable bound => proper.Contains(bound.Name),
        Expr.List { Tail: null or Expr.Literal { Value: Nil } } => true,
        Expr.List { Tail: Expr.Variable tail } => proper.Contains(tail.Name),
        Expr.ListComprehension => true,
        Expr.Call { DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Flatten, Arguments.Count: 1 } => true,
        _ => false
    };
}
