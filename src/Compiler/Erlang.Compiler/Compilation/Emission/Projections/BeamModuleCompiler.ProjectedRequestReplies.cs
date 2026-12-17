using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedRequestReplies(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity != 3
                || function.Clauses.Count < 2 || ReadProjectedReplyDefault(function.Clauses[^1], failure) is not { } fallback)
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, CallbackArm>>();
            foreach (var group in function.Clauses.SkipLast(1).GroupBy(row =>
                row.Patterns[0] is Erlang.Pattern.Tuple tuple ? tuple.Items.Count : 0))
            {
                bool shared = group.Count() > 1;
                if (group.Key < 2 || group.Key + function.Arity >= FirstReservedXRegister)
                    return false;

                var tags = new SortedDictionary<Atom, CallbackArm>(MapKeyOrder);
                foreach (var row in group)
                {
                    if (row is not
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, ..]
                            } pattern,
                            Erlang.Pattern.Variable from, Erlang.Pattern.Variable state],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var body },
                            Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable value, Expr.Variable retained] }]
                            }
                        }
                        || !DistinctBindings(state, binding) || !IndependentVariables(
                            pattern.Items.Skip(1),
                            state,
                            from,
                            binding
                        )
                        || pattern.Items.Skip(1).Any(IsWildcard) || value.Name != binding.Name || retained.Name != state.Name)
                        return false;

                    var fields = pattern.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                    if (ReadDeferredReply(
                        body,
                        state,
                        fields,
                        reply.Value,
                        shared,
                        from
                    ) is not { } arm || !tags.TryAdd(tag, arm))
                        return false;
                }

                groups.Add(group.Key, tags);
            }

            if (groups.Count < 2)
                return false;

            var labels = groups.Keys.Reverse().ToDictionary(width => width, _ => Label());
            int other = Label();
            int reject = fallback.Universal ? other : failure;
            owner.EmitTupleArityDispatch(reject, groups.Keys.Select(w => (w, labels[w])).ToArray(), typeFailure: other);
            foreach (var (width, tags) in groups.Reverse())
            {
                Mark(labels[width]);
                owner.EmitTuplePart(0, 0, function.Arity);
                if (tags.Count == 1)
                {
                    owner.EmitAtomTest(function.Arity, tags.First().Key.Name, reject);
                    tags.First().Value.Emit(0, failure);
                    continue;
                }

                for (int i = 1; i < width; i++)
                    owner.EmitTuplePart(0, i, function.Arity + i);

                var starts = tags.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
                EmitAtomMatrixSelection(function.Arity, reject, tags.Keys.Select(tag => (tag, starts[tag])));
                foreach (var (tag, arm) in tags.Reverse())
                {
                    Mark(starts[tag]);
                    arm.Emit(0, failure);
                }
            }

            Mark(other);
            fallback.Emit();

            return true;
        }

        private (bool Universal, Action Emit)? ReadProjectedReplyDefault(Clause row, int failure)
        {
            if (row is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom atom },
                        Erlang.Pattern.Variable sender, Erlang.Pattern.Variable kept],
                    Body: Expr.Tuple { Items: [Expr.Literal status, var literal, Expr.Variable forwarded] }
                }
                && !IsWildcard(kept) && sender.Name != kept.Name && kept.Name == forwarded.Name
                && TryFoldSourceConstant(literal, out var result))
            {
                return (false, () =>
                {
                    owner.EmitAtomTest(0, atom.Name, failure);
                    EmitOwnedRecordHeap(4, 3);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(status.Value);
                    owner.LiteralOperand(result);
                    owner.Operand(XRegisterTag, 2);
                    owner.instructions.WriteByte(Return);
                }
                );
            }

            if (row is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable request, Erlang.Pattern.Variable origin, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [var message, Expr.List { Tail: null } args] } report,
                            Expr.Tuple { Items: [Expr.Literal tag, var body, Expr.Variable retained] }
                        ]
                    }
                }
                || !DistinctBindings(request, origin, state) || retained.Name != state.Name
                || !MatchesVariables(args.Items, request, origin) || !TryFoldSourceConstant(message, out var prefix)
                || !TryResolveOrdinaryCallTarget(report, out var target) || ReadNestedTagResult(body, request) is not { } error)
            {
                return null;
            }

            return (true, () =>
            {
                EmitFrameAllocation(3, 2, 2 * ConsHeapWords);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                EmitWindowSingleton(XRegisterTag, 1, 0);
                EmitFormatCons(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    1
                );
                owner.EmitConstant(prefix, 0);
                EmitBranchCall(report with { Module = target }, location);
                EmitOwnedRecordHeap(10, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(error.Inner);
                owner.Operand(YRegisterTag, 1);
                EmitWrappingPair(error.Outer, 0);
                EmitStateReply(
                    tag.Value,
                    2,
                    0,
                    updated: false
                );
            }
            );
        }

        // A catch has two exits but both put their value in X0. Only
        // the state crosses the call. Project shared fields without
        // overwriting the original arguments needed on tag mismatch.
        private CallbackArm? ReadProjectedCatch(
            Expr.Call call,
            Erlang.Pattern.Variable[] fields,
            Term status,
            bool shared
        )
        {
            int offset = call.Arguments.Count - fields.Length;
            if (offset < 0 || call.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(call, out var target)
                || !MatchesVariables(call.Arguments.Skip(offset).ToArray(), fields)
                || ReadConstantArguments(call.Arguments.Take(offset)) is not { } prefix)
            {
                return null;
            }

            return new(
                0,
                0,
                (_, _) =>
            {
                int live = 3;
                var moves = new List<(int Destination, int Source)>();
                for (int i = 0; i < fields.Length; i++)
                {
                    int source;
                    if (shared)
                    {
                        source = 4 + i;
                    }
                    else
                    {
                        // The state still occupies X2. Reuse the tuple
                        // register for its last field once the tag matched.
                        source = i + 1 == fields.Length ? 0 : i == 0 ? 1 : i + 2;
                        owner.EmitTuplePart(0, i + 1, source);
                    }

                    live = Math.Max(live, source + 1);
                    if (source != offset + i)
                    {
                        moves.Add((offset + i, source));
                    }
                }

                int done = Label();
                EmitFrameAllocation(live, 2);
                SaveOutgoingX(2, 0);
                owner.Op(CatchEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, done);
                owner.EmitOrderedTailMoves(moves, prefix.Select((term, n) => (n, term)).ToList());
                EmitBranchCall(call with { Module = target }, location);
                Mark(done);
                owner.Op(CatchEnd, YRegisterTag, 1);
                EmitProjectedReply(
                    status,
                    XRegisterTag,
                    0,
                    0,
                    2
                );
            }
            );
        }

        private CallbackArm? ReadDeferredReply(
            Expr expression,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable[] fields,
            Term status,
            bool shared,
            Erlang.Pattern.Variable from
        )
        {
            if (expression is Expr.Catch { Operand: Expr.Call caught })
            {
                return ReadProjectedCatch(
                    caught,
                    fields,
                    status,
                    shared
                );
            }

            if (!shared)
            {
                if (fields is [var a, var b] && expression is Expr.Call pair && MatchesVariables(
                    pair.Arguments,
                    a,
                    b,
                    state
                )
                    && TryResolveOrdinaryCallTarget(pair, out _))
                    return new(
                        0,
                        0,
                        (_, _) =>
                    {
                        EmitFrameAllocation(3, 1);
                        SaveOutgoingX(2, 0);
                        owner.EmitTuplePart(0, 1, 1);
                        owner.EmitTuplePart(0, 2, 0);
                        owner.Op(Swap, XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                        EmitBranchCall(pair, location);
                        EmitProjectedReply(
                            status,
                            XRegisterTag,
                            0,
                            0,
                            1
                        );
                    }
                    );

                if (fields is not [var key, var original, var updated]
                    || ReadCheckedBinaryChoice(
                        expression,
                        state,
                        key,
                        original,
                        IsWildcard(from) ? [updated] : [updated, from]
                    ) is not { } choice
                    || choice.Accepted is not Expr.Sequence { Items: [Expr.Call action, var accepted] }
                    || !MatchesVariables(
                        action.Arguments,
                        key,
                        updated,
                        state
                    ) || !TryResolveOrdinaryCallTarget(action, out _)
                    || !TryFoldSourceConstant(accepted, out var success))
                    return null;

                return new(
                    0,
                    0,
                    (_, _) =>
                {
                    int mismatch = Label();
                    int other = Label();
                    int join = Label();
                    EmitFrameAllocation(3, 4);
                    EmitFrameInitialization(0, 1);
                    SaveOutgoingX(2, 2);
                    SaveOutgoingX(0, 3);
                    SaveRequestField(0, 1, 1);
                    ReloadOutgoingY(1, 1);
                    owner.MoveToX0(XRegisterTag, 2);
                    var at = EmitBinaryChoice(
                        choice,
                        other,
                        mismatch,
                        () => owner.EmitTuplePart(
                            3,
                            2,
                            0,
                            YRegisterTag
                        )
                    );
                    owner.EmitTuplePart(
                        3,
                        3,
                        1,
                        YRegisterTag
                    );
                    ReloadOutgoingY(2, 2);
                    ReloadOutgoingY(1, 0);
                    ClearDetailSlots(0, 1, 3);
                    EmitBranchCall(action, at);
                    owner.EmitConstant(success, 0);
                    JumpTo(join);
                    Mark(mismatch);
                    owner.EmitConstant(choice.Mismatch, 0);
                    JumpTo(join);
                    Mark(other);
                    owner.EmitConstant(choice.Other, 0);
                    Mark(join);
                    EmitProjectedReply(
                        status,
                        XRegisterTag,
                        0,
                        2,
                        4
                    );
                }
                );
            }

            if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _) || call.Arguments.Count >= FirstReservedXRegister)
                return null;

            var values = fields.Select((v, i) => (v.Name, Register: i + 4)).ToDictionary(p => p.Name, p => p.Register, StringComparer.Ordinal);
            values.Add(state.Name, 2);
            var registers = new List<(int, int)>();
            var constants = new List<(int, Term)>();
            var list = new List<int>();
            for (int i = 0; i < call.Arguments.Count; i++)
            {
                var argument = call.Arguments[i];
                if (argument is Expr.Variable variable && values.TryGetValue(variable.Name, out int index))
                {
                    if (i != index)
                        registers.Add((i, index));
                }
                else if (TryFoldSourceConstant(argument, out var constant))
                    constants.Add((i, constant));
                else if (list.Count == 0 && argument is Expr.List { Items.Count: > 0, Tail: null } cells)
                {
                    foreach (var cell in cells.Items)
                    {
                        if (cell is not Expr.Variable element || !values.TryGetValue(element.Name, out int source))
                            return null;

                        list.Add(source);
                    }

                    if (i != 0)
                        registers.Add((i, 0));
                }
                else
                    return null;
            }

            if (registers.Select(move => move.Item2).Distinct().Count() != registers.Count)
                return null;

            return new(
                0,
                0,
                (_, _) =>
            {
                EmitFrameAllocation(4 + fields.Length, 1, ConsHeapWords * list.Count);
                SaveOutgoingX(2, 0);
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (i == list.Count - 1)
                        EmitWindowSingleton(XRegisterTag, list[i], 0);
                    else
                        EmitDigitCons(XRegisterTag, list[i]);
                }

                owner.EmitOrderedTailMoves(registers, constants);
                EmitBranchCall(call, location);
                EmitProjectedReply(
                    status,
                    XRegisterTag,
                    0,
                    0,
                    1
                );
            }
            );
        }
    }
}
