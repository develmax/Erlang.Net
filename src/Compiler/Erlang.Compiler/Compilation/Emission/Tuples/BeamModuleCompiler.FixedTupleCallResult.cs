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

        // In a boolean branch the bypass can still need an input that dies
        // in the call on the other edge. Split their trim epochs at the branch.
        // Keep the selector in its saved register across an intervening
        // notification. When the closing call consumes a field, split off
        // its sibling before the notification. Otherwise sink both reads.
        private bool TryEmitNotifiedProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable from, Pattern.Variable id, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable select, Value: Expr.Call { Arguments: [Expr.Variable lookup, var start] } prepare },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable token, Value: Expr.Call
                            {
                                Arguments: [
                        var eventName, Expr.Variable sender, Expr.Variable identity, var initial]
                            } notify
                        },
                    Expr.Case { Value: Expr.Variable decision, Clauses.Count: 2 } choice]
                    }
                }]
                || !DistinctBindings(
                    key,
                    from,
                    id,
                    state,
                    select,
                    token
                )
                || key.Name != lookup.Name || sender.Name != from.Name || identity.Name != id.Name || decision.Name != select.Name
                || !TryFoldSourceConstant(start, out var startValue) || !TryFoldSourceConstant(eventName, out var eventValue)
                || !TryFoldSourceConstant(initial, out var initialValue)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(notify, out _))
            {
                return false;
            }

            Expr? yes = null;
            Expr? no = null;
            foreach (var row in choice.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom which }] })
                {
                    return false;
                }

                if (which.Name == ErlangBooleanAtoms.True)
                {
                    yes = row.Body;
                }
                else if (which.Name == ErlangBooleanAtoms.False)
                {
                    no = row.Body;
                }
            }

            if (no is not Expr.Sequence { Items: [var skip, Expr.Tuple { Items: [var early, Expr.Variable kept] }] }
                || kept.Name != state.Name || !TryFoldSourceConstant(early, out var constant)
                || yes is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] },
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Call { DynamicRemote: false, Arguments.Count: 0 } seed,
                            Expr.Variable input, var mode, Expr.Variable remaining]
                        } produce
                    },
                    var done, ..]
                } branch
                || !DistinctBindings(
                    key,
                    from,
                    id,
                    state,
                    select,
                    token,
                    first,
                    second
                )
                || input.Name != key.Name || remaining.Name != state.Name || !TryFoldSourceConstant(mode, out var flag)
                || !HasOrdinaryClosedTryTarget(produce) || !HasFixedTupleCallResult(produce, 2)
                || seed.Module is null && !TryResolveOrdinaryCallTarget(seed, out _)
                || !Notification(skip, out var skipped, out var skipEvent)
                || !Notification(done, out var completed, out var completeEvent))
            {
                return false;
            }

            Expr.Match? check = null;
            Expr.Call consumer;
            Term? expected = null;
            Term? argument = null;
            Term? tag = null;
            if (branch.Items is [_, _, Expr.Match
                {
                    Pattern: Pattern.Literal literal,
                    Value: Expr.Call { Arguments: [Expr.Variable target, var operand] } checkedCall
                } match,
                    Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal wrap, Expr.Variable payload] }, Expr.Variable saved] }]
                && target.Name == key.Name && payload.Name == first.Name && saved.Name == second.Name
                && TryFoldSourceConstant(operand, out argument))
            {
                check = match;
                consumer = checkedCall;
                expected = literal.Value;
                tag = wrap.Value;
            }
            else if (branch.Items is [_, _, Expr.Tuple { Items: [Expr.Call call, Expr.Variable survivor] }]
                && survivor.Name == second.Name && MatchesVariables(call.Arguments, key, first))
            {
                consumer = call;
            }
            else
            {
                return false;
            }

            if (!TryResolveOrdinaryCallTarget(consumer, out _))
            {
                return false;
            }

            int success = Label();
            int bypass = Label();
            int invalid = Label();
            int mismatch = check is null ? 0 : Label();
            EmitBranchFrame(function.Arity, 2);
            owner.EmitConstant(startValue, 1);
            var at = EmitBranchCall(prepare, location);
            ReloadOutgoingY(4, 1);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(3, 2);
            owner.EmitConstant(initialValue, 3);
            owner.EmitConstant(eventValue, 0);
            at = EmitBranchCall(notify, at);
            SaveOutgoingX(0, 0);
            owner.Op(SelectValue, YRegisterTag, 1);
            owner.EmitMembershipSelectTable(invalid, [(Term.A(ErlangBooleanAtoms.False), bypass), (Term.A(ErlangBooleanAtoms.True), success)]);
            Mark(success);
            PreserveAndTrim(
                0,
                1,
                1,
                5
            );
            var producedAt = EmitBranchCall(seed, at);
            owner.EmitConstant(flag, 2);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(4, 1);
            if (check is null)
            {
                owner.InitStackSlot(1);
            }
            else
            {
                PreserveAndTrim(
                    0,
                    1,
                    1,
                    4
                );
            }

            producedAt = EmitBranchCall(produce, producedAt);
            if (check is null)
            {
                owner.EmitTuplePart(
                    0,
                    1,
                    1,
                    outputTag: YRegisterTag
                );
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(3, 1);
                SaveOutgoingX(0, 3);
                ReloadOutgoingY(0, 3);
                PreserveAndTrim(
                    1,
                    2,
                    2,
                    3
                );
            }
            else
            {
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(0, 3);
                EmitRangeTrim(2, 2);
            }

            owner.EmitConstant(completeEvent, 0);
            var closingAt = EmitBranchCall(completed, producedAt);
            if (check is null)
            {
                EmitSavedTuplePart(
                    1,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(2, 0);
                PreserveAndTrim(
                    0,
                    2,
                    2,
                    1
                );
                EmitBranchCall(consumer, closingAt);
                EmitOwnedRecordHeap(3, 1);
            }
            else
            {
                owner.EmitConstant(argument!, 1);
                ReloadOutgoingY(1, 0);
                PreserveAndTrim(
                    0,
                    1,
                    1,
                    1
                );
                EmitBranchCall(consumer, closingAt);
                EmitColumnComparison(0, expected!, mismatch);
                EmitOwnedRecordHeap(6, 0);
                EmitSavedTuplePart(
                    0,
                    0,
                    XRegisterTag,
                    0
                );
                EmitSavedTuplePart(
                    0,
                    1,
                    XRegisterTag,
                    1
                );
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag!);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(check is null ? YRegisterTag : XRegisterTag, check is null ? 0 : 1);
            owner.EmitFrameReturn(1);
            Mark(bypass);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(4, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            PreserveAndTrim(
                2,
                5,
                5,
                1
            );
            owner.EmitConstant(skipEvent, 0);
            EmitBranchCall(skipped, at);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(constant);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            if (check is not null)
            {
                EmitBinaryDetailBadMatch(mismatch, check, consumer);
            }

            Mark(invalid);
            if (CaseSourceLocation(choice) is { } source)
            {
                owner.EmitLine(source);
            }

            owner.Op(CaseEnd, YRegisterTag, 1);

            return true;

            bool Notification(Expr body, out Expr.Call effect, out Term message)
            {
                effect = DiscardedCall(body)!;
                message = null!;

                return effect is { Arguments: [var value, Expr.Variable recipient, Expr.Variable reference, Expr.Variable previous] }
                    && recipient.Name == from.Name && reference.Name == id.Name && previous.Name == token.Name
                    && TryFoldSourceConstant(value, out message) && TryResolveOrdinaryCallTarget(effect, out _);
            }

            void PreserveAndTrim(
                int sourceSlot,
                int destination,
                int count,
                int left
            )
            {
                owner.MoveRegister(
                    YRegisterTag,
                    sourceSlot,
                    YRegisterTag,
                    destination
                );
                EmitRangeTrim(count, left);
            }
        }

        private bool TryEmitBranchProduct(FunctionDefinition function)
        {
            if (function.Arity == 4 && TryEmitNotifiedProduct(function))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable state],
                        Body: Expr.Case { Value: Expr.Call selector, Clauses.Count: 2 } choice
                    }]
                || !DistinctBindings(key, state)
                || ReadEntryCall(selector, [key.Name, state.Name]) is not { } entry)
            {
                return false;
            }

            Expr? yes = null;
            Expr? no = null;
            foreach (var arm in choice.Clauses)
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom discriminator }] })
                {
                    return false;
                }

                if (discriminator.Name == ErlangBooleanAtoms.True)
                {
                    yes = arm.Body;
                }
                else if (discriminator.Name == ErlangBooleanAtoms.False)
                {
                    no = arm.Body;
                }
            }

            if (no is not Expr.Tuple { Items: [var fallback, Expr.Variable kept] } || kept.Name != state.Name
                || !TryFoldSourceConstant(fallback, out var constant)
                || yes is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                        Value: Expr.Call { Arguments: [Expr.Call { Arguments: [], DynamicRemote: false } seed, ..] } call
                    }, ..]
                } branch
                || !DistinctBindings(
                    key,
                    state,
                    first,
                    second
                )
                || !HasOrdinaryClosedTryTarget(call)
                || seed.Module is null && !TryResolveOrdinaryCallTarget(seed, out _)
                || ReadEntryCall(
                    call,
                    [],
                    [state.Name, key.Name],
                    preparedOperand: 0
                ) is not { SavedInputs: { } loads } produce
                || !loads.Any(load => load.Source == 0)
                || !HasFixedTupleCallResult(call, 2))
            {
                return false;
            }

            // beam_ssa_opt sinks projections to their first use. Keep the
            // product across an effect only if neither field feeds that call.
            var empty = new Dictionary<string, int>(StringComparer.Ordinal);
            CallArgumentConstructions? result;
            Expr.Call consumer;
            EntryCall? checkedCall;
            Term? expected;
            int consumed = -1;
            if (branch.Items is [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Literal literal, Value: Expr.Call { Arguments: [Expr.Variable input, ..] } effect
                }, Expr.Tuple returned]
                && input.Name == key.Name && ReadEntryCall(effect, [key.Name]) is { } effectPlan
                && effectPlan.Moves.Count == 0 && effectPlan.Constants.Count + 1 == effect.Arguments.Count)
            {
                consumer = effect;
                checkedCall = effectPlan;
                expected = literal.Value;
                var fields = new Dictionary<string, int>(StringComparer.Ordinal) { [first.Name] = 0, [second.Name] = 1 };
                result = ReadCallArgumentConstructions(
                    [returned],
                    -1,
                    empty,
                    inputs: fields
                );
            }
            else if (branch.Items is [_, Expr.Tuple
            {
                Items: [Expr.Call
                {
                    Arguments: [Expr.Variable target, Expr.Variable operand]
                } use, Expr.Variable survivor]
            } output]
                && target.Name == key.Name && TryResolveOrdinaryCallTarget(use, out _)
                && (operand.Name == first.Name && survivor.Name == second.Name
                    || operand.Name == second.Name && survivor.Name == first.Name))
            {
                consumer = use;
                checkedCall = null;
                expected = null;
                consumed = operand.Name == first.Name ? 0 : 1;
                var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [survivor.Name] = 0 };
                result = ReadCallArgumentConstructions(
                    [output],
                    -1,
                    saved,
                    inputs: empty,
                    priorResult: use
                );
            }
            else
            {
                return false;
            }

            if (result is null)
            {
                return false;
            }

            int success = Label();
            int bypass = Label();
            int mismatch = expected is null ? 0 : Label();
            int invalid = Label();
            EmitBranchFrame(function.Arity, 0);
            EmitEntryCall(entry);
            EmitBooleanSelector(success, bypass, invalid);
            var at = EmitBranchCall(seed, CallLocation(selector, location));
            EmitEntryCallArguments(produce);
            foreach (var load in loads.OrderByDescending(load => load.Destination))
            {
                ReloadOutgoingY(load.Source, load.Destination);
            }

            if (expected is not null)
            {
                EmitRangeTrim(1, 1);
            }
            else
            {
                owner.InitStackSlot(0);
            }

            Call(call.Module, call.Function, call.Arguments.Count);
            if (expected is not null)
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitEntryCall(checkedCall!, at);
                EmitColumnComparison(0, expected, mismatch);
                EmitOwnedRecordHeap(result.Constructions.Sum(step => step.HeapWords), 0);
                for (int index = 0; index < 2; index++)
                {
                    EmitSavedTuplePart(
                        0,
                        index,
                        XRegisterTag,
                        index
                    );
                }
            }
            else
            {
                owner.EmitTuplePart(0, consumed, 1);
                owner.EmitTuplePart(
                    0,
                    1 - consumed,
                    0,
                    outputTag: YRegisterTag
                );
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                EmitBranchCall(consumer, at);
            }

            EmitCallArgumentConstructions(result, -1, heapChecked: expected is not null);
            owner.EmitFrameReturn(1);
            Mark(bypass);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(constant);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(function.Arity);
            if (expected is not null)
            {
                Mark(mismatch);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;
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
                    case Expr.Receive receive:
                        // Waiting and skipped messages have no normal result.
                        // Every selected clause and the timeout body can return.
                        PushClauses(receive.Clauses);
                        if (receive.After is { } timeoutBody)
                        {
                            pending.Push(timeoutBody);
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
