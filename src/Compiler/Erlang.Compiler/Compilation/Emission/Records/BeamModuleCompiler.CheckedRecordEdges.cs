using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool ReadSingletonRecordPattern(
            Erlang.Pattern candidate,
            out Atom tag,
            out int width,
            out int index,
            out Erlang.Pattern field
        )
        {
            tag = null!;
            width = 0;
            index = -1;
            field = null!;
            if (candidate is not Erlang.Pattern.Tuple shape || !ReadOnlyField(shape, out index, out tag))
            {
                return false;
            }

            width = shape.Items.Count;
            field = shape.Items[index];

            return true;
        }

        // All operands of a direct call and the enclosing case selector
        // have completed normally on the incoming edge. A prior record
        // match in the same sequence is also a proof. Never cross a catch,
        // an unselected alternative, or a boundary introducing new names.
        private bool HasCheckedRecordEdge(
            FunctionDefinition function,
            int parameter,
            string name,
            int arity
        )
        {
            if (!CanEmitClosedTryTuple(function) || owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            {
                return false;
            }

            return HasProvenRecordInput(
                function,
                parameter,
                name,
                arity
            )
                || HasOnlyLocalCalls(function, function.Arity, Checked);

            bool Shape(Erlang.Pattern pattern) => pattern is Erlang.Pattern.Tuple tuple && tuple.Items.Count == arity
                && HasTupleTag(tuple, out var tag) && tag.Name == name;

            bool Checked(FunctionDefinition caller, Expr.Call site)
            {
                if (site.Arguments[parameter] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard
                    || caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, site)) is not { } row)
                {
                    return false;
                }

                if (site.Arguments.Any(Established))
                {
                    return true;
                }

                foreach (var ancestor in LocalFunctionEntries.Walk(row.Body))
                {
                    if (ancestor is Expr.Case choice && choice.Clauses.Any(arm => HasUnshadowedInvocation(arm, site))
                        && Established(choice.Value))
                    {
                        return true;
                    }

                    if (ancestor is not Expr.Sequence sequence)
                    {
                        continue;
                    }

                    for (int index = 1; index < sequence.Items.Count; index++)
                    {
                        if (LocalFunctionEntries.Walk(sequence.Items[index]).Any(item => ReferenceEquals(item, site))
                            && sequence.Items.Take(index).Any(Established))
                        {
                            return true;
                        }
                    }
                }

                return false;

                bool Established(Expr expression) => expression switch
                {
                    Expr.RecordAccess { Value: Expr.Variable read } field =>
                        read.Name == input.Name && field.Name == name && field.Arity == arity,
                    Expr.RecordUpdate { Value: Expr.Variable read } update =>
                        read.Name == input.Name && update.Name == name && update.Arity == arity,
                    Expr.Match match => ProvesMatch(match) || Established(match.Value),
                    Expr.Tuple tuple => tuple.Items.Any(Established),
                    Expr.Call { DynamicRemote: false } call => call.Arguments.Any(Established),
                    Expr.Sequence items => items.Items.Any(Established),
                    Expr.Block block => Established(block.Body),
                    Expr.Case decision => Established(decision.Value),
                    _ => false
                };

                bool ProvesMatch(Expr.Match match)
                {
                    bool record = false;
                    bool bound = false;
                    Expr current = match;
                    while (current is Expr.Match step)
                    {
                        record |= Shape(step.Pattern);
                        bound |= step.Pattern is Erlang.Pattern.Variable variable && variable.Name == input.Name;
                        current = step.Value;
                    }

                    return record && (bound || current is Expr.Variable same && same.Name == input.Name);
                }
            }
        }
    }
}
