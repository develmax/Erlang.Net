namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static bool HasSortedMappedTupleInput(
        Expr source,
        Clause parent,
        Expr.ListComprehension comprehension,
        int arity,
        Atom? tag
    )
    {
        // beam_call_types copies the element type through unary sort and
        // reverse. Follow only dominating bindings in this clause. A proper
        // result alone says nothing about its elements or their tags.
        if (comprehension.Qualifiers is [ComprehensionQualifier.Generator])
        {
            Expr producer = source;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (true)
            {
                if (producer is Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.Sort or ListModuleNames.Reverse,
                        DynamicRemote: false, Arguments: [var inner]
                    })
                {
                    producer = inner;
                    continue;
                }

                if (producer is Expr.Variable binding && visited.Add(binding.Name)
                    && ReadDominatingComprehensionValue(parent, comprehension, binding.Name) is { } value)
                {
                    producer = value;
                    continue;
                }

                break;
            }

            if (producer is Expr.Call
                {
                    Module: MapModuleNames.Module, Function: MapModuleNames.ToList, DynamicRemote: false, Arguments.Count: 1
                })
            {
                // Every successful enumeration yields pairs, even when
                // neither the keys nor the values have a known type.
                return arity == 2 && tag is null;
            }

            if (producer is Expr.ListComprehension { Items: [var element] } && ReturnsRequestedTuple(element))
            {
                return true;
            }
        }

        if (source is not Expr.Call
            {
                Module: "lists", Function: "sort", DynamicRemote: false, Arguments: [Expr.Variable input]
            }
            || ReadDominatingComprehensionValue(parent, comprehension, input.Name) is not Expr.ListComprehension
            {
                Items: [Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Variable argument] }],
                Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Variable item }]
            } mapped
            || argument.Name != item.Name || callback.Name == item.Name
            || ReadClosedListClosure(parent, mapped, callback.Name) is not { Clauses: [var mapper] })
        {
            return false;
        }

        // A successful comprehension constructs a proper list. Sorting that list preserves every element.
        return ReturnsRequestedTuple(mapper.Body);

        bool ReturnsRequestedTuple(Expr expr) => expr switch
        {
            Expr.Tuple tuple => tuple.Items.Count == arity
                && (tag is null || tuple.Items[0] is Expr.Literal literal && tag.Equals(literal.Value)),
            Expr.Case decision => decision.Clauses.Count != 0 && decision.Clauses.All(clause => ReturnsRequestedTuple(clause.Body)),
            _ => false
        };
    }

    private static Expr? ReadDominatingComprehensionValue(
        Clause clause,
        Expr.ListComprehension comprehension,
        string name
    )
    {
        if (clause.Body is not Expr.Sequence sequence || ClauseBindsName(clause.Patterns, name))
        {
            return null;
        }

        Expr? binding = null;
        foreach (Expr expression in sequence.Items)
        {
            var consumer = expression is Expr.Match match ? match.Value : expression;
            if (ReferenceEquals(consumer, comprehension)
                || consumer is Expr.Call { DynamicRemote: false, Arguments: [var sole] } && ReferenceEquals(sole, comprehension))
            {
                return binding;
            }

            if (binding is null && expression is Expr.Match { Pattern: Pattern.Variable variable, Value: var value }
                && variable.Name == name)
            {
                binding = value;
            }
        }

        return null;
    }
}
