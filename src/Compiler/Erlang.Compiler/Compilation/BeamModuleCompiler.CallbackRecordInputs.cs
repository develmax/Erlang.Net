using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The callee may appear directly in the body of a lifted callback.
        // In that case the latest lexical head is the proof site. Only use
        // calls in its immediate evaluation sequence, never another nested
        // closure or a comprehension that can shadow the alias.
        private bool HasCallbackRecordInput(FunctionDefinition target, int position, EventRecord record)
        {
            if (owner.IsDeclaredNative((target.Name, target.Arity)))
                return false;

            return HasOnlyLocalCalls(
                target,
                target.Arity,
                (caller, site) =>
            {
                if (site.Arguments[position] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard)
                    return false;

                var callbacks = LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk)
                    .OfType<Expr.Fun>().SelectMany(fun => fun.Clauses);
                foreach (var arm in callbacks)
                {
                    if (arm.Body is not Expr.Sequence sequence || !sequence.Items.Any(item =>
                        ReferenceEquals(item, site) || item is Expr.Match binding && ReferenceEquals(binding.Value, site)))
                        continue;

                    return arm.Patterns.Any(HasAlias);
                }

                return false;

                bool HasAlias(Erlang.Pattern pattern)
                {
                    if (pattern is Erlang.Pattern.Tuple tuple)
                        return tuple.Items.Any(HasAlias);

                    if (pattern is not AliasPattern alias || !TryReadPatternAlias(alias, out var key, out var shape))
                        return false;

                    return key.Name == input.Name && shape is Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } checkedTuple
                        && tag.Equals(record.Tag) && checkedTuple.Items.Count == record.Count;
                }
            }
            );
        }
    }
}
