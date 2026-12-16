using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed class MemberDispatch(EventRecord record, int failure)
        {
            internal EventRecord Record { get; } = record;
            internal int Failure { get; } = failure;
            internal int Otherwise { get; set; }
            internal int ReturnState { get; set; }
            internal int BadRecord { get; set; }
            internal Term? Marker { get; set; }
            internal BeamSourceLocation? Access { get; set; }

            internal bool Matches(EventRecord input) => input.Tag.Equals(Record.Tag) && input.Count == Record.Count;

            internal bool Unchanged(Expr body, Erlang.Pattern.Variable state) =>
                body is Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable original] }
                && original.Name == state.Name && tag.Value.Equals(Marker);
        }

        // Partition by tuple width first. A miss before the tag test must
        // retain both arguments for the final clause. After a unique tag
        // selects the same record as that clause, an invalid record fails
        // the function directly even when the message has more fields.
        private bool TryEmitMemberDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !owner.CoreMapCallsEnabled || function.Clauses is not [_, ..,
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable message, var head]
                } last]
                || ReadEventRecord(head) is not { Alias: { } state } record || !DistinctBindings(message, state)
                || record.Fields.ContainsKey(message.Name))
                return false;

            var flow = new MemberDispatch(record, failure);
            if (ReadMemberExtension(
                last.Body,
                flow,
                message,
                state
            ) is not { } fallback)
                return false;

            var widths = new SortedDictionary<int, List<Clause>>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause.Patterns is not [Erlang.Pattern.Tuple tuple, _])
                    return false;

                if (!widths.TryGetValue(tuple.Items.Count, out var rows))
                    widths.Add(tuple.Items.Count, rows = []);

                rows.Add(clause);
            }

            var blocks = new List<(int Arity, Action Emit)>();
            foreach (var (width, rows) in widths)
            {
                var plan = width switch
                {
                    2 => ReadLocalEventGroup(rows, flow),
                    3 => ReadIndexedEventGroup(rows, flow),
                    4 when rows is [var update] => ReadIndexedReplacement(update, flow),
                    5 => ReadNestedEventGroup(rows, flow),
                    _ => null
                };
                if (plan is null)
                    return false;

                blocks.Add((width, plan));
            }

            flow.Otherwise = Label();
            flow.ReturnState = Label();
            flow.BadRecord = flow.Access.HasValue ? Label() : 0;
            var arms = blocks.Select(block => (block.Arity, block.Emit, Target: Label())).ToArray();
            owner.EmitTupleArityDispatch(flow.Otherwise, arms.Select(arm => (arm.Arity, arm.Target)).ToArray());
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Target);
                arm.Emit();
            }

            Mark(flow.ReturnState);
            EmitMemberUnchanged(
                flow,
                XRegisterTag,
                1,
                null
            );
            Mark(flow.Otherwise);
            EmitMemberRecordTest(flow);
            fallback();
            if (flow.Access is { } line)
            {
                Mark(flow.BadRecord);
                owner.EmitLine(line);
                owner.Op(BadRecord, XRegisterTag, 1);
            }

            return true;
        }

        private void EmitMemberRecordTest(MemberDispatch flow) =>
            EmitDetailRecordTest(
                1,
                flow.Record.Count,
                flow.Record.Tag,
                flow.Failure
            );

        private void EmitMemberUnchanged(
            MemberDispatch flow,
            int tag,
            int source,
            int? slots
        )
        {
            EmitOwnedRecordHeap(3, tag == XRegisterTag ? source + 1 : 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(flow.Marker!);
            owner.Operand(tag, source);
            if (slots is int width)
                owner.EmitFrameReturn(width);
            else
                owner.instructions.WriteByte(Return);
        }

        private sealed record MemberReturn(
            Atom Tag,
            int Arity,
            int Field,
            Term? Marker,
            Expr.Call? Tail,
            Term? Header
        );

        private Action? ReadMemberExtension(
            Expr body,
            MemberDispatch flow,
            Erlang.Pattern.Variable message,
            Erlang.Pattern.Variable state
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Call
                        {
                            Arguments: [Expr.Variable receiver, Expr.Literal probe, Expr.Literal count]
                        } query, Right: Expr.Call apply
                    },
                    Clauses: [_, ..,
                    {
                        Guard: null, Patterns: [var ignored], Body: Expr.Tuple
                        {
                            Items: [
                    Expr.Literal defaultTag, Expr.Variable unchanged]
                        }
                    }]
                } choice
                || !TryResolveOrdinaryCallTarget(query, out _) || !flow.Record.Fields.TryGetValue(receiver.Name, out int index)
                || ReadCheckedMember(apply, flow.Record) is not { Arguments: [Expr.Variable input, Expr.RecordAccess field] } method
                || method.Index != index || input.Name != message.Name || !ReadsCheckedMember(field, flow.Record)
                || !IsEffectWildcard(ignored) || unchanged.Name != state.Name)
                return null;

            var variants = new SortedDictionary<int, Dictionary<Atom, MemberReturn>>();
            foreach (var clause in choice.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, .., Erlang.Pattern.Variable value]
                        } tuple]
                    }
                    || tuple.Items.Count >= FirstReservedXRegister || !IndependentVariables(tuple.Items.Skip(1), message, state)
                    || tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().Any(v => IsWildcard(v) || flow.Record.Fields.ContainsKey(v.Name)))
                    return null;

                Expr.RecordUpdate update;
                Term? marker = null;
                Expr.Call? tail = null;
                Term? header = null;
                if (tuple.Items.Count == 2 && clause.Body is Expr.Tuple { Items: [Expr.Literal tagOnly, Expr.RecordUpdate direct] })
                {
                    update = direct;
                    marker = tagOnly.Value;
                }
                else if (tuple.Items.Count == 3 && clause.Body is Expr.Tuple
                {
                    Items: [Expr.Literal wrapped, Expr.Call
                    {
                        Arguments: [Expr.Variable forwarded, Expr.RecordUpdate changed]
                    } call]
                }
                    && tuple.Items[1] is Erlang.Pattern.Variable payload && payload.Name == forwarded.Name
                    && TryResolveOrdinaryCallTarget(call, out _))
                {
                    update = changed;
                    marker = wrapped.Value;
                    tail = call;
                }
                else if (tuple.Items.Count >= 3 && clause.Body is Expr.Call
                {
                    Arguments: [Expr.Tuple { Items: [Expr.Literal start, ..] } result, Expr.RecordUpdate next]
                } more
                    && MatchesVariables(result.Items.Skip(1).ToArray(), tuple.Items.Skip(1).SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray())
                    && TryResolveOrdinaryCallTarget(more, out _))
                {
                    update = next;
                    tail = more;
                    header = start.Value;
                }
                else
                    return null;

                if (update is not { Value: Expr.Variable old, Fields: [{ Value: Expr.Variable assigned } write] }
                    || update.Name != flow.Record.Tag.Name || update.Arity != flow.Record.Count || old.Name != state.Name
                    || assigned.Name != value.Name || write.Index <= 0 || write.Index >= flow.Record.Count)
                    return null;

                int width = tuple.Items.Count;
                if (!variants.TryGetValue(width, out var group))
                    variants.Add(width, group = []);

                if (!group.TryAdd(tag, new(
                    tag,
                    width,
                    write.Index,
                    marker,
                    tail,
                    header
                )))
                    return null;
            }

            if (variants.Count < 2 || variants.Values.Any(group => group.Count > 1 && group.Values.Any(row => row.Header is null)))
                return null;

            flow.Marker = defaultTag.Value;

            return () =>
            {
                int available = Label();
                int miss = Label();
                int invalid = Label();
                EmitFrameAllocation(2, 3);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                SaveRequestField(1, index, 0);
                owner.EmitConstant(probe.Value, 1);
                owner.EmitConstant(count.Value, 2);
                ReloadOutgoingY(0, 0);
                var at = EmitBranchCall(query, location);
                EmitBooleanSelector(available, miss, invalid);
                EmitSavedRecordField(1, field.Index, 1);
                ReloadOutgoingY(0, 2);
                owner.EmitConstant(method.Method, 3);
                ReloadOutgoingY(2, 0);
                ClearDetailSlots(0, 2);
                at = EmitPreparedApply(
                    apply,
                    2,
                    null,
                    at
                );
                var widths = variants.Select(entry => (Width: entry.Key, Group: entry.Value, Target: Label())).ToArray();
                owner.EmitTupleArityDispatch(miss, widths.Select(row => (row.Width, row.Target)).ToArray());
                foreach (var (width, group, target) in widths.Reverse())
                {
                    Mark(target);
                    owner.EmitTuplePart(0, 0, 1);
                    if (group.Count == 1)
                    {
                        var branch = group.Values.Single();
                        owner.EmitAtomTest(1, branch.Tag.Name, miss);
                        EmitMemberReturn(
                            flow.Record.Count,
                            branch,
                            at,
                            false
                        );
                        continue;
                    }

                    for (int i = 1; i < width - 1; i++)
                        owner.EmitTuplePart(0, i, i + 1);

                    owner.EmitTuplePart(0, width - 1, 0);
                    var rows = group.Values.OrderBy(row => row.Tag, MapKeyOrder).Select(row => (row, Label: Label())).ToArray();
                    EmitLiteralBranches(1, miss, rows.Select(arm => ((Term)arm.row.Tag, arm.Label)).ToArray());
                    foreach (var arm in rows.Reverse())
                    {
                        Mark(arm.Label);
                        EmitMemberReturn(
                            flow.Record.Count,
                            arm.row,
                            at,
                            true
                        );
                    }
                }

                Mark(miss);
                EmitMemberUnchanged(
                    flow,
                    YRegisterTag,
                    1,
                    3
                );
                Mark(invalid);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ErlangErrorReasons.BadArgument)), (XRegisterTag, 0));
                owner.EmitLine(CallLocation(query, location));
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 3);
            };
        }

        private void EmitMemberReturn(
            int width,
            MemberReturn branch,
            BeamSourceLocation at,
            bool projected
        )
        {
            int extra = branch.Tail is null ? 3 : branch.Header is null ? 0 : branch.Arity;
            EmitOwnedRecordHeap(width + 1 + extra, projected ? branch.Arity : 1);
            int destination = branch.Tail is null ? 0 : 1;
            int value = projected ? 0 : destination;
            if (!projected)
                owner.EmitTuplePart(0, branch.Arity - 1, value);

            EmitStackRecordUpdateTo(
                width,
                1,
                destination,
                width < RecordUpdateArityLimit,
                (branch.Field, XRegisterTag, value, 0)
            );
            if (branch.Tail is null)
            {
                EmitMatchPair(branch.Marker!);
                owner.EmitFrameReturn(3);
            }
            else if (branch.Header is null)
            {
                owner.EmitTuplePart(0, 1, 0);
                EmitRangeTrim(3, 0);
                EmitBranchCall(branch.Tail, at);
                EmitOwnedRecordHeap(3, 1);
                EmitMatchPair(branch.Marker!);
                owner.EmitFrameReturn(0);
            }
            else
            {
                int end = branch.Arity - 2;
                if (!projected)
                {
                    for (int i = 1; i <= end; i++)
                        owner.EmitTuplePart(0, i, i == end ? 0 : i + 1);
                }

                owner.EmitTupleHeader(XRegisterTag, branch.Arity - 1);
                owner.LiteralOperand(branch.Header);
                for (int i = 1; i <= end; i++)
                    owner.Operand(XRegisterTag, !projected && i == end ? 0 : i + 1);

                EmitProtectedProjectionTail(branch.Tail, 3, at);
            }
        }

        private static SortedDictionary<Atom, List<Clause>>? ReadTaggedMemberRows(List<Clause> clauses)
        {
            var groups = new SortedDictionary<Atom, List<Clause>>(MapKeyOrder);
            foreach (var clause in clauses)
            {
                if (clause.Patterns[0] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] })
                    return null;

                if (!groups.TryGetValue(tag, out var rows))
                    groups.Add(tag, rows = []);

                rows.Add(clause);
            }

            return groups;
        }

        private Action? ReadLocalEventGroup(List<Clause> clauses, MemberDispatch flow)
        {
            if (ReadTaggedMemberRows(clauses) is not { Count: > 1 } groups)
                return null;

            var arms = new SortedDictionary<Atom, Action?>(MapKeyOrder);
            foreach (var (tag, rows) in groups)
            {
                if (rows is [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [_, var unused] }, Erlang.Pattern.Variable old] } same]
                    && !IsWildcard(old) && IndependentVariables([unused], old) && flow.Unchanged(same.Body, old))
                {
                    arms.Add(tag, null);
                    continue;
                }

                if (flow.Access is not null || rows is not [
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable target] }, Erlang.Pattern.Variable state],
                        Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable test, Right: Expr.Call zero }
                    } guard,
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable key] }, Erlang.Pattern.Variable prior],
                        Body: Expr.Sequence { Items: [var step, var result] }
                    }]
                    || !DistinctBindings(target, state) || target.Name != test.Name || !IsImmediateBif(zero) || zero.Function != AutoImportNames.Node
                    || !flow.Unchanged(guard.Body, state) || !DistinctBindings(key, prior) || !flow.Unchanged(result, prior)
                    || UnusedValue(step) is not Expr.Call
                    {
                        Arguments: [
                        Expr.Tuple { Items: [Expr.RecordAccess { Value: Expr.Variable left } a, Expr.Variable carried] },
                        Expr.Tuple { Items: [Expr.Literal marker, Expr.Call make, Expr.RecordAccess { Value: Expr.Variable right } b] }]
                    } call
                    || a.Name != flow.Record.Tag.Name || b.Name != a.Name || a.Arity != flow.Record.Count || b.Arity != a.Arity
                    || a.Index <= 0 || a.Index >= b.Index || b.Index >= a.Arity || left.Name != prior.Name || right.Name != prior.Name
                    || carried.Name != key.Name || !IsImmediateBif(make) || !TryResolveOrdinaryCallTarget(call, out _))
                    return null;

                flow.Access = a.SourceLine == 0 ? CallLocation(call, location) : new(a.PreprocessorFile ?? location.File, a.SourceLine);
                arms.Add(
                    tag,
                    () =>
                {
                    owner.EmitTuplePart(0, 1, 0);
                    EmitNullaryValue(zero, 2);
                    owner.Op(ExactNotEqualTest, LabelTag, flow.ReturnState);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitTypedRegister(2, AtomTypeBits);
                    EmitDetailRecordTest(
                        1,
                        a.Arity,
                        flow.Record.Tag,
                        flow.BadRecord
                    );
                    EmitFrameAllocation(2, 1, 3 + 4);
                    SaveOutgoingX(1, 0);
                    EmitNullaryValue(make, 1);
                    EmitSavedRecordField(0, a.Index, 2);
                    EmitSavedRecordField(0, b.Index, 3);
                    owner.EmitTagMatchTuple(0, (XRegisterTag, 2), (XRegisterTag, 0));
                    owner.EmitTupleHeader(XRegisterTag, 3, 1);
                    owner.LiteralOperand(marker.Value);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 3);
                    EmitBranchCall(call, location);
                    EmitMemberUnchanged(
                        flow,
                        YRegisterTag,
                        0,
                        1
                    );
                }
                );
            }

            return () =>
            {
                owner.EmitTuplePart(0, 0, 2);
                var labels = arms.Select(pair => (pair.Key, pair.Value, Target: pair.Value is null ? flow.ReturnState : Label())).ToArray();
                EmitLiteralBranches(2, flow.Otherwise, labels.Select(arm => ((Term)arm.Key, arm.Target)).ToArray());
                foreach (var arm in labels.Reverse())
                {
                    if (arm.Value is not { } emit)
                        continue;

                    Mark(arm.Target);
                    emit();
                }
            };
        }

        private sealed record ProjectedNotification(
            CheckedMember Method,
            Expr.Call Node,
            int High,
            int Low
        );

        private ProjectedNotification? ReadProjectedNotification(
            Expr.Call notify,
            EventRecord record,
            Erlang.Pattern.Variable peer,
            Erlang.Pattern.Variable changed
        )
        {
            if (ReadCheckedMember(notify, record) is not
                {
                    Arguments: [
                    Expr.Call { Function: AutoImportNames.Node } node, Expr.Variable argument,
                    Expr.RecordAccess high, Expr.RecordAccess low]
                } method
                || !owner.ResolvesErlangBif(node) || !MatchesVariables(node.Arguments, peer) || changed.Name != argument.Name
                || !ReadsCheckedMember(high, record) || !ReadsCheckedMember(low, record) || low.Index >= high.Index)
                return null;

            return new(
                method,
                node,
                high.Index,
                low.Index
            );
        }

        private void EmitProjectedNotification(
            ProjectedNotification notify,
            BeamSourceLocation previous,
            int peer,
            int state,
            int module,
            int frame,
            int drop
        )
        {
            owner.EmitCallLine(notify.Node, previous);
            EmitUnaryGuardInstruction(AutoImportNames.Node, 0);
            owner.Operand(YRegisterTag, peer);
            owner.Operand(XRegisterTag, 1);
            EmitSavedRecordField(state, notify.Low, 3);
            EmitSavedRecordField(state, notify.High, 2);
            owner.EmitConstant(notify.Method.Method, 5);
            ReloadOutgoingY(module, 4);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            if (drop > 0)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    module
                );
                EmitRangeTrim(drop, frame - drop);
            }
            else
                ClearDetailSlots(module);

            EmitPreparedApply(
                notify.Method.Call,
                4,
                null,
                CallLocation(notify.Node, previous)
            );
        }

        private sealed record MemberPairWrite(int First, int Second, Term Tag);

        private static MemberPairWrite? ReadMemberPairWrite(
            Expr body,
            EventRecord record,
            Erlang.Pattern.Variable result,
            Erlang.Pattern.Variable peers
        )
        {
            if (body is not Expr.Tuple
                {
                    Items: [Expr.Literal tag, Expr.RecordUpdate
                    {
                        Value: Expr.Variable previous, Fields: [
                        { Value: Expr.Variable value } first, { Value: Expr.Variable table } second]
                    } update]
                }
                || previous.Name != record.Alias?.Name || update.Name != record.Tag.Name || update.Arity != record.Count
                || value.Name != result.Name || table.Name != peers.Name
                || first.Index <= 0 || first.Index >= second.Index || second.Index >= record.Count)
                return null;

            return new(first.Index, second.Index, tag.Value);
        }

        private void EmitMemberPairWrite(
            EventRecord record,
            MemberPairWrite plan,
            int frame,
            int live,
            (int Tag, int Value) first,
            (int Tag, int Value) second
        )
        {
            EmitOwnedRecordHeap(record.Count + 1 + 3, live);
            EmitStackRecordUpdate(
                record.Count,
                frame - 1,
                false,
                (plan.First, first.Tag, first.Value, 0),
                (plan.Second, second.Tag, second.Value, MapTypeBits)
            );
            EmitMatchPair(plan.Tag);
            owner.EmitFrameReturn(frame);
        }

        private static bool IndependentMembers(EventRecord record, params Erlang.Pattern.Variable[] bindings) =>
            DistinctBindings(bindings) && bindings.All(v => v.Name != record.Alias?.Name && !record.Fields.ContainsKey(v.Name));
    }
}
