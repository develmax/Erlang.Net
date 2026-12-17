using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Propagate the proper-list fact through local parameter forwarding.
        // An is_list guard by itself is insufficient: nonempty improper lists
        // satisfy the BEAM test. It can exclude an independently proved atom.
        private bool HasProperForwardedColumn(
            FunctionDefinition function,
            int column,
            Atom? sentinel = null,
            Expr.Call? loop = null
        )
        {
            var visiting = new HashSet<(string, int, int)>();
            bool seeded = false;
            bool allowAnyAtom = false;

            return Check(function, column) && seeded;

            bool Check(FunctionDefinition target, int index)
            {
                var key = (target.Name, target.Arity, index);
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || !visiting.Add(key))
                {
                    return false;
                }

                bool all = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, site) =>
                {
                    if (ReferenceEquals(site, loop))
                    {
                        return true;
                    }

                    if (site.Arguments[index] is not Expr.Variable input)
                    {
                        return Accept(site.Arguments[index]);
                    }

                    if (input.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }

                    foreach (var row in caller.Clauses)
                    {
                        if (!HasUnshadowedInvocation(row, site))
                        {
                            continue;
                        }

                        if (row.Body is Expr.Sequence sequence)
                        {
                            foreach (var action in sequence.Items)
                            {
                                if (LocalFunctionEntries.Walk(action).Any(item => ReferenceEquals(item, site)))
                                {
                                    break;
                                }

                                if (action is Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var value }
                                    && variable.Name == input.Name && Accept(value))
                                {
                                    return true;
                                }
                            }
                        }

                        int parameter = Array.FindIndex(row.Patterns.ToArray(), shape =>
                            shape is Erlang.Pattern.Variable argument && argument.Name == input.Name);
                        if (parameter < 0)
                        {
                            return false;
                        }

                        bool previous = allowAnyAtom;
                        if (ReferenceEquals(target, function) && loop is not null && row.Body is Expr.Case decision
                            && decision.Clauses.Any(branch => branch.Guard is { } guard
                                && IsDirectStateBif(guard, AutoImportNames.IsList, input.Name)
                                && LocalFunctionEntries.Walk(branch.Body).Any(item => ReferenceEquals(item, site))))
                        {
                            allowAnyAtom = true;
                        }

                        bool accepted = Check(caller, parameter);
                        allowAnyAtom = previous;

                        return accepted;
                    }

                    return false;
                }
                );
                visiting.Remove(key);

                return all;
            }

            bool Accept(Expr value)
            {
                if (value is Expr.Literal { Value: Atom atom })
                {
                    return allowAnyAtom || atom.Equals(sentinel);
                }

                if (IsProperListValue(value, []) || value is Expr.Call source && HasOrdinaryClosedTryTarget(source)
                    && localFunctions[(source.Function, source.Arguments.Count)] is
                    { HasNilTerminatedMapperResult: true })
                {
                    seeded = true;

                    return true;
                }

                return false;
            }
        }

        private bool TryEmitProvenUnaryMapper(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper || !function.HasNilTerminatedMapperResult
                || !CanEmitClosedTryTuple(function) || function.Arity != 1 || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List { Items: [Expr.Call project], Tail: Expr.Call recur }
                },
                { Guard: null, Patterns: [var nil], Body: var result },
                { Guard: null, Body: Expr.Call }
                ]
                || !IsEmptyListPattern(nil) || !IsNilExpression(result) || !DistinctBindings(item, tail)
                || !MatchesVariables(project.Arguments, [item]) || !HasOrdinaryClosedTryTarget(project)
                || !MatchesVariables(recur.Arguments, [tail]) || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur)
                || !HasProperForwardedColumn(function, 0, loop: recur))
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(project, location);
            owner.EmitMappingResult(entries[(function.Name, 1)], at == location ? null : location);
            Mark(empty);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
