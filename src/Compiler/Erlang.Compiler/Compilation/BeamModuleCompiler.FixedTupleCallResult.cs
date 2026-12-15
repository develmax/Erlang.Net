namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasFixedTupleCallResult(Expr.Call root, int arity) => HasFixedTupleResult([root], arity);

        internal bool HasFixedTupleResult(FunctionDefinition definition, int arity) =>
            !owner.IsDeclaredNative((definition.Name, definition.Arity))
            && HasFixedTupleResult(definition.Clauses.Select(clause => clause.Body), arity);

        private bool HasFixedTupleResult(IEnumerable<Expr> roots, int arity) => HasTupleResult(roots, arity);

        // A tagged test can use the tuple type even when return arities differ.
        private bool HasTupleResult(
            IEnumerable<Expr> roots,
            int? arity,
            bool requireAtomTag = false,
            HashSet<Atom>? tags = null
        )
        {
            var visited = new HashSet<(string Name, int Arity)>();
            var pending = new Stack<Expr>(roots);
            bool hasTuple = false;
            while (pending.TryPop(out Expr? expression))
            {
                switch (expression)
                {
                    case Expr.Tuple tuple when arity is null || tuple.Items.Count == arity:
                        if (requireAtomTag && (tuple.Items.Count == 0 || !IsAtomTag(tuple.Items[0])))
                        {
                            return false;
                        }

                        if (tags is not null)
                        {
                            if (tuple.Items is not [Expr.Literal { Value: Atom literal }, ..])
                            {
                                return false;
                            }

                            tags.Add(literal);
                        }

                        hasTuple = true;
                        break;
                    case Expr.Literal { Value: TupleTerm tupleValue } when arity is null || tupleValue.Items.Count == arity:
                        if (requireAtomTag && tupleValue.Items is not [Atom, ..])
                        {
                            return false;
                        }

                        if (tags is not null)
                        {
                            if (tupleValue.Items is not [Atom first, ..])
                            {
                                return false;
                            }

                            tags.Add(first);
                        }

                        hasTuple = true;
                        break;
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        pending.Push(sequence.Items[^1]);
                        break;
                    case Expr.Block block:
                        pending.Push(block.Body);
                        break;
                    case Expr.Try attempt:
                        // Only normal exits of the body or its handlers can
                        // supply the result. The value of after is discarded.
                        if (attempt.Clauses.Count == 0)
                        {
                            pending.Push(attempt.Body);
                        }
                        else
                        {
                            PushClauses(attempt.Clauses);
                        }

                        PushClauses(attempt.Catches);
                        break;
                    case Expr.Case decision:
                        // A whole-value pattern returned unchanged has exactly
                        // the scrutinee's shape on the successful match edge.
                        foreach (var arm in decision.Clauses)
                        {
                            bool returnsSelector = arm is { Patterns: [var pattern], Body: Expr.Variable value }
                                && (pattern is Erlang.Pattern.Variable name && name.Name == value.Name && !IsWildcard(name)
                                    || pattern is AliasPattern alias && TryReadPatternAlias(alias, out var whole, out _)
                                        && whole.Name == value.Name && !IsWildcard(whole));
                            pending.Push(returnsSelector ? decision.Value : arm.Body);
                        }

                        break;
                    case Expr.If conditional:
                        PushClauses(conditional.Clauses);
                        break;
                    case Expr.Call { Function: AutoImportNames.ListToTuple, Arguments.Count: 1 } conversion
                        when arity is null && !requireAtomTag && owner.ResolvesErlangBif(conversion):
                        // Failure does not return. No particular arity follows from successful conversion.
                        hasTuple = true;
                        break;
                    case Expr.Call call when owner.IsKnownNonreturningLocalResult(call):
                        break;
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var signature = (call.Function, call.Arguments.Count);
                        if (!localFunctions.TryGetValue(signature, out var callee) || owner.IsDeclaredNative(signature))
                        {
                            return false;
                        }

                        // A terminal local call contributes the callee's return
                        // leaves. Visiting each signature once closes recursive
                        // edges without treating a cycle alone as evidence.
                        if (visited.Add(signature))
                        {
                            PushClauses(callee.Clauses);
                        }

                        break;
                    default:
                        return false;
                }
            }

            return hasTuple;

            bool IsAtomTag(Expr field) => field is Expr.Literal { Value: Atom }
                || field is Expr.Call { Function: AutoImportNames.ListToAtom, Arguments.Count: 1 } convert
                && owner.ResolvesErlangBif(convert);

            void PushClauses(IReadOnlyList<Clause> clauses)
            {
                foreach (Clause clause in clauses)
                {
                    pending.Push(clause.Body);
                }
            }
        }
    }
}
