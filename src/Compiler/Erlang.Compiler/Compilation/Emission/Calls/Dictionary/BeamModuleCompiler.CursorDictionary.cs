using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Propagate a projection through tuple matches and local tail calls.
        // A recursive edge is inductive only for the same projection. Each
        // proof must also have a terminating witness.
        private bool HasCursorColumn(FunctionDefinition function, int parameter)
        {
            var callers = new HashSet<(string, int, int)>();

            return Entry(function, parameter);

            bool Entry(FunctionDefinition target, int column)
            {
                var key = (target.Name, target.Arity, column);
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || !callers.Add(key))
                {
                    return false;
                }

                bool valid = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    if (call.Arguments[column] is not Expr.Variable argument)
                    {
                        return false;
                    }

                    var row = caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call));
                    if (row is null)
                    {
                        return false;
                    }

                    int binding = FindAtomParameter(row.Patterns, argument.Name);
                    if (binding >= 0)
                    {
                        return Entry(caller, binding);
                    }

                    if (row.Body is not Expr.Sequence sequence)
                    {
                        return false;
                    }

                    foreach (var statement in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(statement).Any(expr => ReferenceEquals(expr, call)))
                        {
                            return false;
                        }
                        if (statement is Expr.Match { Value: Expr.Call produce } match
                            && Projection(match.Pattern, argument.Name) is { } path)
                        {
                            return ProvesCursorResult(produce, path, null);
                        }
                    }

                    return false;
                }
                );
                callers.Remove(key);

                return valid;
            }
        }

        private static int[]? Projection(Erlang.Pattern field, string name)
        {
            if (field is Erlang.Pattern.Tuple tuple)
            {
                for (int i = 0; i < tuple.Items.Count; ++i)
                {
                    if (Projection(tuple.Items[i], name) is { } nested)
                    {
                        return [i, .. nested];
                    }
                }
            }

            return field is Erlang.Pattern.Variable variable && variable.Name == name ? [] : null;
        }

        private bool ProvesCursorResult(Expr.Call root, int[] projection, int? tupleWidth)
        {
            var visiting = new Dictionary<(string, int), int[]>();
            bool witness = false;

            return Prove(root, projection, []) && witness;

            bool Prove(Expr expression, int[] path, IReadOnlyList<Expr> definitions)
            {
                if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
                {
                    return false;
                }

                switch (expression)
                {
                    case Expr.Sequence sequence when sequence.Items.Count > 0:
                        return Prove(sequence.Items[^1], path, sequence.Items.SkipLast(1).ToArray());
                    case Expr.Case choice:
                        return choice.Clauses.All(arm => Prove(arm.Body, path, definitions));
                    case Expr.If condition:
                        return condition.Clauses.All(arm => Prove(arm.Body, path, definitions));
                    case Expr.Variable variable:
                        for (int i = 0; i < definitions.Count; ++i)
                        {
                            if (definitions[i] is Expr.Match binding && Projection(binding.Pattern, variable.Name) is { } fields)
                            {
                                return Prove(binding.Value, [.. fields, .. path], definitions.Take(i).ToArray());
                            }
                        }

                        return false;
                    case Expr.Tuple tuple when path.Length != 0:
                        return path[0] < tuple.Items.Count && Prove(tuple.Items[path[0]], path[1..], definitions);
                    case Expr.Call { Module: null, DynamicRemote: false } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target):
                        var key = (target.Name, target.Arity);
                        if (owner.IsDeclaredNative(key))
                        {
                            return false;
                        }
                        if (visiting.TryGetValue(key, out var previous))
                        {
                            return previous.SequenceEqual(path);
                        }

                        visiting.Add(key, path);
                        bool all = target.Clauses.All(row => Prove(row.Body, path, []));
                        visiting.Remove(key);

                        return all;
                    case Expr.Call call when TryResolveOrdinaryCallTarget(call, out var module, allowControlTransfer: true):
                        if (module == ErlangModuleNames.Module && IsControlTransfer(call.Function, call.Arguments.Count))
                        {
                            return true;
                        }
                        if (tupleWidth is null && path.Length == 0 && module == ListModuleNames.Module
                            && call.Function == ListModuleNames.Reverse && call.Arguments.Count == 1)
                        {
                            witness = true;

                            return true;
                        }

                        return false;
                    default:
                        if (path.Length == 0 && (tupleWidth is int width
                            ? expression is Expr.Tuple result && result.Items.Count == width
                            : expression is Expr.List { Tail: null } || IsNilExpression(expression)))
                        {
                            witness = true;

                            return true;
                        }

                        return false;
                }
            }
        }

        private bool TryEmitProjectedDictionary(FunctionDefinition function, int failure)
        {
            if (function.Arity != 3 || recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.IsInlineFailure || function.Clauses.Count < 2)
            {
                return false;
            }

            var leaves = new Dictionary<Term, PrefixDispatch>();
            Action? fallback = null;
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [var first, var second, Erlang.Pattern.Variable carried],
                        Body: Expr.Tuple
                    } || fallback is not null)
                {
                    return false;
                }

                var scope = new CursorBindings();
                if (!scope.Bind(carried, 2))
                {
                    return false;
                }
                if (IsEmptyListPattern(first) && second is Erlang.Pattern.Literal { Value: Cons text })
                {
                    if (ReadCursorExit(clause.Body, scope) is not { } exit || PlanCursorExit(exit) is not { } emit
                        || !leaves.TryAdd(text, new(0, _ => emit())))
                    {
                        return false;
                    }
                }
                else if (first is Erlang.Pattern.Variable prefix && second is Erlang.Pattern.Variable key
                    && scope.Bind(prefix, 0) && scope.Bind(key, 1)
                    && ReadCursorExit(clause.Body, scope) is { } other && PlanCursorExit(other) is { } plan)
                {
                    fallback = plan;
                }
                else
                {
                    return false;
                }
            }

            int miss = failure;
            if (leaves.Count < 2 || !HasCursorColumn(function, 0) || !HasCursorColumn(function, 1)
                || PlanPrefixDispatch(
                    leaves,
                    3,
                    () => miss,
                    true,
                    typedList: true
                ) is not { } split)
            {
                return false;
            }
            if (fallback is not null)
            {
                miss = owner.nextLabel + split.Labels;
            }

            owner.Op(IsNil, LabelTag, miss);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.EmitNonemptyList(1, miss);
            split.Emit(1);
            if (fallback is not null)
            {
                Mark(Label());
                fallback();
            }

            return true;
        }
    }
}
