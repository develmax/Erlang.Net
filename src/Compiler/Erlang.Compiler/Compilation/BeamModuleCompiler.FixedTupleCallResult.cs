using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_type narrows a union of tagged tuples on each size
        // edge. Check every normal exit (including recursive producers)
        // before using size as the only discriminator.
        private bool TryEmitTaggedListContinuation(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity < 4
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Case { Value: Expr.Call read } choice
                } clause] || choice.Clauses.Count < 2 || !HasOrdinaryClosedTryTarget(read))
            {
                return false;
            }

            int last = function.Arity - 1;
            var inputs = clause.Patterns.Take(last).OfType<Erlang.Pattern.Variable>().Append(head).ToArray();
            if (inputs.Length != function.Arity || !DistinctBindings([.. inputs, tail]) || !MatchesVariables(read.Arguments, inputs))
            {
                return false;
            }

            var tags = new Dictionary<int, Atom>();
            var arms = new List<(int Width, Action Emit)>();
            foreach (var row in choice.Clauses)
            {
                if (row.Guard is not null || row.Patterns is not [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, .., Erlang.Pattern.Variable end] } pattern]
                    || !tags.TryAdd(pattern.Items.Count, tag))
                {
                    return false;
                }

                var values = pattern.Items.Skip(1).OfType<Erlang.Pattern.Variable>().ToArray();
                if (values.Length != pattern.Items.Count - 1 || IsWildcard(end)
                    || !DistinctBindings([.. inputs, tail, .. values.Where(v => !IsWildcard(v))]))
                {
                    return false;
                }

                if (row.Body is Expr.Tuple product && product.Items.Count == values.Length
                    && product.Items[^1] is Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable rest }
                    && rest.Name == tail.Name && value.Name == end.Name
                    && !values.Any(IsWildcard)
                    && MatchesVariables(product.Items.SkipLast(1).ToArray(), values[..^1]))
                {
                    arms.Add((pattern.Items.Count, () => ReturnProduct(values.Length)));
                }
                else if (row.Body is Expr.Call recur && recur.Function == function.Name && HasOrdinaryClosedTryTarget(recur)
                    && values.Length == last && recur.Arguments.Count == function.Arity
                    && recur.Arguments is [Expr.Variable first, .., Expr.Literal { Value: Integer reset },
                        Expr.List { Items: [Expr.Literal { Value: Integer seed }, Expr.Variable current], Tail: Expr.Variable remaining }]
                    && first.Name == inputs[0].Name && remaining.Name == tail.Name && current.Name == end.Name
                    && !values.Skip(1).Any(IsWildcard)
                    && MatchesVariables(recur.Arguments.Skip(1).SkipLast(2).ToArray(), values[1..^1]))
                {
                    arms.Add((pattern.Items.Count, () => Continue(reset, seed)));
                }
                else
                {
                    return false;
                }
            }

            // A second tag at one size must not invalidate proofs for
            // unrelated sizes. Preserve the original tuple on failure.
            var returned = new HashSet<(int Arity, Atom Tag)>();
            if (!HasTupleResult([read], null, returned: returned))
            {
                return false;
            }

            owner.EmitNonemptyList(last, failure);
            EmitFrameAllocation(function.Arity, 2);
            SaveOutgoingX(0, 1);
            owner.EmitListParts(
                last,
                XRegisterTag,
                last,
                YRegisterTag,
                0
            );
            EmitBranchCall(read, location);
            var schedule = arms.OrderByDescending(item => item.Width).Select(item => (Arm: item, Start: Label())).ToArray();
            int invalid = Label();
            owner.EmitKnownTupleArities(invalid, schedule.Reverse().Select(item => (item.Arm.Width, item.Start)).ToArray());
            foreach (var (arm, start) in schedule)
            {
                Mark(start);
                var tag = tags[arm.Width];
                if (returned.Any(pair => pair.Arity == arm.Width && !pair.Tag.Equals(tag)))
                {
                    owner.EmitTuplePart(0, 0, 1);
                    owner.Op(ExactEqualTest, LabelTag, invalid);
                    owner.EmitTypedRegister(1, AtomTypeBits);
                    owner.LiteralOperand(tag);
                }

                arm.Emit();
            }

            Mark(invalid);
            EmitCaseEnd(null);

            return true;

            void ReturnProduct(int count)
            {
                EmitOwnedRecordHeap(count + 3, 1);
                var fields = new (int Tag, int Value)[count];
                for (int i = 1; i < count; i++)
                {
                    owner.EmitTuplePart(0, i, i);
                    fields[i - 1] = (XRegisterTag, i);
                }

                owner.EmitTuplePart(0, count, 0);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0,
                    0
                );
                fields[^1] = (XRegisterTag, 0);
                owner.EmitTagMatchTuple(0, fields);
                owner.EmitFrameReturn(2);
            }

            void Continue(Integer reset, Integer seed)
            {
                // Build the final argument before the parallel copy.
                // X0 still holds the source for the other projections.
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTuplePart(0, last, 1);
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    0,
                    1
                );
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(seed);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, last);
                for (int i = 2; i < last; i++)
                {
                    owner.EmitTuplePart(0, i, i - 1);
                }

                owner.EmitConstant(reset, last - 1);
                ReloadOutgoingY(1, 0);
                int target = owner.LocalCallTarget(function.Name, function.Arity, entries[(function.Name, function.Arity)]);
                EmitTailLocal(target, function.Arity, 2);
            }
        }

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
            HashSet<Atom>? tags = null,
            HashSet<(int Arity, Atom Tag)>? returned = null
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
                        if (returned is not null)
                        {
                            if (tuple.Items is not [Expr.Literal { Value: Atom tag }, ..])
                            {
                                return false;
                            }

                            returned.Add((tuple.Items.Count, tag));
                        }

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
                        if (returned is not null)
                        {
                            if (tupleValue.Items is not [Atom constant, ..])
                            {
                                return false;
                            }

                            returned.Add((tupleValue.Items.Count, constant));
                        }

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
                        when arity is null && !requireAtomTag && returned is null && owner.ResolvesErlangBif(conversion):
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
