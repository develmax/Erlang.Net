using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BufferedSlice(
            Expr.Call Reverse,
            Expr.Call Length,
            ColumnListCall Trace,
            Expr.Call Cut,
            Expr.Call Report,
            int Offset,
            int Identity,
            Term Category,
            Term Heading,
            Erlang.Pattern.Variable Data,
            Erlang.Pattern.Variable? Count
        );

        private bool TryEmitBufferedReceive(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || !entries.TryGetValue((function.Name, 3), out int entry) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable channel, Erlang.Pattern.Variable pending],
                        Body: Expr.Receive
                        {
                            Timeout: Expr.Call { Arguments: [Expr.RecordAccess projection, var interval] } timer,
                            Clauses: var handlers, After: Expr.Sequence expiry
                        }
                    }]
                || !DistinctBindings(state, channel, pending) || !TryResolveOrdinaryCallTarget(timer, out _)
                || !TryFoldSourceConstant(interval, out var duration) || projection.Arity >= RecordUpdateArityLimit)
            {
                return false;
            }

            const int frame = 6;
            const int stateSlot = frame - 1;
            const int channelSlot = frame - 2;
            const int pendingSlot = frame - 3;
            const int packetSlot = frame - 4;
            int width = projection.Arity;
            int offset = -1;
            int counter = -1;
            bool seededCounter = false;
            long minimum = 0;
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var flow = new CursorFlow();
            var after = new List<CursorBlock>();
            var scan = new CursorBlock { Incoming = true };
            var skip = new CursorBlock(() => owner.Op(LoopReceiveEnd, LabelTag, scan.Label)) { Incoming = true };
            var wait = new CursorBlock { Incoming = true };
            var table = new SortedDictionary<Atom, CursorBlock>(Comparer<Atom>.Create(CompareAtoms));
            var pairs = new CursorBlock { Incoming = true };
            var triples = new CursorBlock { Incoming = true };

            if (!Field(projection) || !PlanExpiry(expiry))
            {
                return false;
            }

            flow.Place(new(() =>
            {
                EmitBranchFrame(3, frame - 3);
                owner.EmitTuplePart(0, projection.Index, 0);
                owner.EmitConstant(duration, 1);
                EmitBranchCall(timer, location);
                SaveOutgoingX(0, packetSlot);
            }));
            scan.Emit = () =>
            {
                owner.Op(LoopReceive, LabelTag, wait.Label);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleArityDispatch(skip.Label, [(2, pairs.Label), (3, triples.Label)]);
            };
            pairs.Emit = () =>
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitMembershipSelect(1, skip.Label, table.Select(item => ((Term)item.Key, item.Value.Label)));
            };
            flow.Place(scan);
            flow.Place(triples);
            flow.Place(pairs);
            var bodies = new Dictionary<Atom, Func<bool>>();
            foreach (var clause in handlers)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom key }, .., Erlang.Pattern.Variable pid]
                        } tuple], Body: Expr.Sequence body
                    }
                    || !IndependentVariables(
                        tuple.Items.Skip(1),
                        state,
                        channel,
                        pending
                    ))
                {
                    return false;
                }
                if (tuple.Items.Count == 3)
                {
                    if (triples.Emit is not null || !PlanAppend(key, pid, body))
                    {
                        return false;
                    }
                }
                else if (tuple.Items.Count != 2 || !bodies.TryAdd(key, () => PlanPair(key, pid, body)))
                {
                    return false;
                }
            }
            foreach (var key in bodies.Keys.OrderByDescending(a => a, table.Comparer))
            {
                if (!bodies[key]())
                {
                    return false;
                }
            }
            if (!seededCounter || table.Count < 2 || triples.Emit is null || offset <= 0 || counter <= 0 || counter == offset || !HasSeeds())
            {
                return false;
            }
            flow.Place(skip);
            flow.Place(wait);
            foreach (var block in after)
            {
                flow.Place(block);
            }

            return flow.Write(this);

            bool HasSeeds()
            {
                bool external = false;
                bool valid = HasOnlyLocalCalls(
                    function,
                    3,
                    (caller, call) =>
                {
                    if (caller.Name == function.Name && caller.Arity == 3)
                    {
                        return edges.Contains(call);
                    }
                    external = true;

                    return call.Arguments[2] is Expr.List { Items.Count: 0, Tail: null }
                        && call.Arguments[0] is Expr.RecordConstruction record && ReadProviderTuple(record) is { Items: var values }
                        && values.Count == width && values[0] is Expr.Literal { Value: Atom tag } && tag.Name == projection.Name
                        && values.Any(v => v is Expr.Variable)
                        && TryFoldSourceConstant(values[counter], out var c) && c is Integer
                        && TryFoldSourceConstant(values[offset], out var pos) && pos is Integer n && n.Value >= minimum;
                }
                );

                return valid && external;
            }

            bool Field(Expr.RecordAccess read, Erlang.Pattern.Variable? source = null) =>
                read.Name == projection.Name && read.Arity == width && read.Index > 0 && read.Index < width
                && read.Value is Expr.Variable record && record.Name == (source ?? state).Name;

            bool Update(Expr.RecordUpdate write, Erlang.Pattern.Variable? source = null) =>
                write.Name == projection.Name && write.Arity == width && write.Fields.Count == 1
                && write.Value is Expr.Variable input && input.Name == (source ?? state).Name;

            bool Names(params Erlang.Pattern.Variable[] names) => DistinctBindings([state, channel, pending, .. names]);

            bool Edge(Expr.Call call) => call is
            {
                Module: null, DynamicRemote: false,
                Arguments: [_, Expr.Variable socket, _]
            } && socket.Name == channel.Name
                && call.Function == function.Name && edges.Add(call);

            bool Same(Expr.Call call) => MatchesVariables(
                call.Arguments,
                state,
                channel,
                pending
            ) && Edge(call);

            void Recur(int slots) => EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, slots);

            void Resume(int slots)
            {
                ReloadOutgoingY(slots - 3, 2);
                ReloadOutgoingY(slots - 2, 1);
                ReloadOutgoingY(slots - 1, 0);
                Recur(slots);
            }

            void EmptyTrace(ColumnListCall trace, int[]? kill = null, int trim = 0)
            {
                owner.EmitConstant(Nil.Value, 1);
                if (kill is { Length: > 0 })
                {
                    owner.EmitSlotKills(kill);
                }
                if (trim > 0)
                {
                    EmitRangeTrim(trim, frame - trim);
                }
                owner.EmitConstant(trace.Prefix[0], 0);
                EmitBranchCall(trace.Call, location);
            }

            bool FreshCount(Expr.Call measure, Erlang.Pattern.Variable data) =>
                measure.Function == AutoImportNames.Length && MatchesVariables(measure.Arguments, data) && owner.ResolvesErlangBif(measure);

            bool Fold(Expr value) => value is Expr.Call
            {
                Module: ListModuleNames.Module, DynamicRemote: false,
                Function: ListModuleNames.Reverse, Arguments: [Expr.Call
                {
                    Module: ListModuleNames.Module,
                    Function: ListModuleNames.Append, DynamicRemote: false
                } append]
            } && MatchesVariables(append.Arguments, pending);

            void EmitFold(Expr.Call reverse, bool retain = false)
            {
                ReloadOutgoingY(pendingSlot, 0);
                if (!retain)
                {
                    owner.EmitSlotKills([pendingSlot]);
                }
                var at = EmitBranchCall((Expr.Call)reverse.Arguments[0], location);
                EmitBranchCall(reverse, at);
            }

            void Measure(
                Expr.Call length,
                int source,
                int kind,
                int target,
                int targetKind,
                int type
            )
            {
                owner.EmitCallLine(length, location);
                EmitUnaryGc(length.Function, kind == XRegisterTag ? 1 : 0);
                owner.EmitTypedRegister(source, type, registerTag: kind);
                owner.Operand(targetKind, target);
            }

            void Write(
                int index,
                int slot,
                int dest,
                int live,
                bool unique,
                Action emit
            )
            {
                EmitOwnedRecordHeap(width + 1, live);
                owner.Op(UpdateRecord, AtomTag, owner.Intern(unique ? UniqueRecordUpdateHint : CopyFreshRecordUpdateHint));
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.EmitTypedRegister(slot, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, dest);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, index + 1);
                emit();
            }

            BufferedSlice? Slice(
                Expr.Call reverse,
                Erlang.Pattern.Variable data,
                Expr trace,
                Expr report,
                Expr.Match? measure = null,
                Erlang.Pattern.Variable? recipient = null
            )
            {
                if (!Fold(reverse) || !Names(data) || recipient?.Name == data.Name
                    || ReadColumnList(trace, 1, 1) is not { } inspect || !MatchesVariables(inspect.Values, data)
                    || report is not Expr.Call
                    {
                        Arguments: [Expr.RecordAccess identity, var category, var heading,
                        Expr.List
                        {
                            Tail: null, Items: [Expr.Call
                            {
                                Arguments: [
                            Expr.Variable payload, Expr.RecordAccess position, var length]
                            } cut]
                        }]
                    } log
                    || !Field(identity) || !Field(position) || position.Index != offset || payload.Name != data.Name
                    || !TryFoldSourceConstant(category, out var kind) || !TryFoldSourceConstant(heading, out var text)
                    || !TryResolveOrdinaryCallTarget(log, out _) || !TryResolveOrdinaryCallTarget(cut, out _))
                {
                    return null;
                }
                if (measure is null && length is Expr.Call inline && FreshCount(inline, data))
                {
                    return new(
                        reverse,
                        inline,
                        inspect,
                        cut,
                        log,
                        position.Index,
                        identity.Index,
                        kind,
                        text,
                        data,
                        null
                    );
                }
                if (measure is { Pattern: Erlang.Pattern.Variable count, Value: Expr.Call size } && Names(data, count)
                    && recipient?.Name != count.Name && length is Expr.Variable extent && extent.Name == count.Name && FreshCount(size, data))
                {
                    return new(
                        reverse,
                        size,
                        inspect,
                        cut,
                        log,
                        position.Index,
                        identity.Index,
                        kind,
                        text,
                        data,
                        count
                    );
                }

                return null;
            }

            void SliceBody(
                BufferedSlice slice,
                int saved,
                bool releaseState,
                bool known = false
            )
            {
                int len = known ? 1 : pendingSlot;
                if (!known)
                {
                    EmitFold(slice.Reverse);
                    if (slice.Count is not null)
                    {
                        Measure(
                            slice.Length,
                            0,
                            XRegisterTag,
                            len,
                            YRegisterTag,
                            ProperListTypeBits
                        );
                    }
                }
                EmitOwnedRecordHeap(ConsHeapWords, known ? 0 : 1);
                EmitBranchCons(() => owner.Operand(known ? YRegisterTag : XRegisterTag, known ? saved : 0), null, 1);
                if (!known)
                {
                    SaveOutgoingX(0, saved);
                }
                owner.EmitConstant(slice.Trace.Prefix[0], 0);
                EmitBranchCall(slice.Trace.Call, location);
                if (known)
                {
                    Measure(
                        slice.Length,
                        saved,
                        YRegisterTag,
                        len,
                        YRegisterTag,
                        ConsTypeBits
                    );
                }
                if (slice.Count is null)
                {
                    Measure(
                        slice.Length,
                        saved,
                        YRegisterTag,
                        2,
                        XRegisterTag,
                        ProperListTypeBits
                    );
                }
                owner.EmitTuplePart(
                    stateSlot,
                    slice.Offset,
                    1,
                    YRegisterTag
                );
                if (slice.Count is not null)
                {
                    ReloadOutgoingY(len, 2);
                    if (!known)
                    {
                        owner.EmitSlotKills([len]);
                    }
                }
                ReloadOutgoingY(saved, 0);
                if (known)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        len,
                        YRegisterTag,
                        saved
                    );
                    EmitRangeTrim(saved, frame - saved);
                }
                else if (slice.Count is null)
                {
                    owner.EmitSlotKills([saved]);
                }
                var at = EmitBranchCall(slice.Cut, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 3);
                owner.EmitTuplePart(
                    stateSlot - (known ? saved : 0),
                    slice.Identity,
                    0,
                    YRegisterTag
                );
                owner.EmitConstant(slice.Heading, 2);
                owner.EmitConstant(slice.Category, 1);
                if (releaseState)
                {
                    owner.EmitSlotKills([stateSlot]);
                }
                EmitBranchCall(slice.Report, at);
            }

            Action? Forward(Expr input, int trim = 0)
            {
                if (input is not Expr.Call { Arguments: [var packet, Expr.Variable socket, Expr.RecordAccess label] } call
                    || socket.Name != channel.Name || !Field(label) || !TryResolveOrdinaryCallTarget(call, out _)
                    || !TryFoldSourceConstant(packet, out var literal))
                {
                    return null;
                }

                return () =>
                {
                    owner.EmitTuplePart(
                        stateSlot - trim,
                        label.Index,
                        2,
                        YRegisterTag
                    );
                    ReloadOutgoingY(channelSlot - trim, 1);
                    owner.EmitConstant(literal, 0);
                    EmitBranchCall(call, location);
                };
            }

            bool PlanExpiry(Expr.Sequence sequence)
            {
                if (!Field(projection) || sequence.Items is not [var first,
                        Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call reverse },
                        Expr.Case
                    {
                        Value: Expr.Variable selected, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null }],
                            Body: Expr.Sequence { Items: [var empty, var send, Expr.Call resume] }
                        },
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.RecordAccess marker, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus, Left: Expr.Call length,
                                    Right: Expr.Literal { Value: Integer step }
                                } add
                            }, Patterns: [var ignored], Body: Expr.Call skipCall
                        },
                        {
                            Guard: null, Patterns: [var any], Body: Expr.Sequence
                            {
                                Items: [var trace, Expr.Match count, var report,
                                Expr.Call
                                {
                                    Arguments: [Expr.RecordUpdate
                                    {
                                        Fields: [
                                            {
                                                Index: var index,
                                                Value: Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Plus, Left: Expr.Variable variable,
                                                    Right: Expr.Literal { Value: Integer increment }
                                                } shift
                                            }]
                                    } update, _, Expr.Variable rest]
                                } next]
                            }
                        }]
                    }]
                    || !IsWildcard(ignored) || !IsWildcard(any) || data.Name != selected.Name || !Field(marker)
                    || marker.Index != index || !Update(update) || rest.Name != pending.Name || !FreshCount(length, data)
                    || !Same(resume) || !Same(skipCall) || !Edge(next) || !increment.Equals(step)
                    || TermOrderLowerBound(step) is not long delta || delta < 0 || delta > long.MaxValue - ListLengthTypeMaximum
                    || ReadColumnList(first, 1, 0) is not { } head || ReadColumnList(empty, 1, 0) is not { } blank
                    || Forward(send, 3) is not { } forward)
                {
                    return false;
                }
                offset = index;
                if (Slice(
                    reverse,
                    data,
                    trace,
                    report,
                    count
                ) is not { Count: { } size } body || size.Name != variable.Name)
                {
                    return false;
                }
                var present = new CursorBlock { Incoming = true };
                var tail = new CursorBlock { Incoming = true };
                wait.Emit = () =>
                {
                    owner.Op(WaitTimeout, LabelTag, scan.Label);
                    owner.Operand(YRegisterTag, packetSlot);
                    owner.instructions.WriteByte(ReceiveTimeout);
                    EmptyTrace(head, [packetSlot]);
                    EmitFold(reverse, true);
                    SaveOutgoingX(0, packetSlot);
                    owner.Op(IsNil, LabelTag, present.Label);
                    owner.EmitTypedRegister(0, ProperListTypeBits);
                    EmptyTrace(blank, trim: 3);
                    forward();
                    Resume(3);
                };
                present.Emit = () =>
                {
                    Measure(
                        length,
                        0,
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        ConsTypeBits
                    );
                    EmitCheckedArithmetic(add.Operator, 1);
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        1,
                        ListLengthTypeMaximum
                    );
                    owner.LiteralOperand(step);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitTuplePart(
                        stateSlot,
                        offset,
                        1,
                        YRegisterTag
                    );
                    owner.Op(ExactEqualTest, LabelTag, tail.Label);
                    owner.EmitTypedRegister(1, IntegerTypeBits, minimum);
                    Result();
                    Resume(frame);
                };
                tail.Emit = () =>
                {
                    SliceBody(
                        body,
                        packetSlot,
                        false,
                        true
                    );
                    var at = location;
                    owner.EmitArithmeticLine(shift.SourceLine, ref at);
                    EmitCheckedArithmetic(shift.Operator, 0);
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        1,
                        ListLengthTypeMaximum,
                        YRegisterTag
                    );
                    owner.LiteralOperand(increment);
                    owner.Operand(XRegisterTag, 0);
                    Write(
                        offset,
                        stateSlot - packetSlot,
                        0,
                        1,
                        true,
                        Result
                    );
                    ReloadOutgoingY(pendingSlot - packetSlot, 2);
                    ReloadOutgoingY(channelSlot - packetSlot, 1);
                    Recur(frame - packetSlot);
                };
                after.AddRange([present, tail]);
                minimum = 1 + delta;

                return true;

                void Result() => owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    1 + delta,
                    ListLengthTypeMaximum + delta
                );
            }


            bool PlanAppend(Atom key, Erlang.Pattern.Variable packet, Expr.Sequence body)
            {
                if (IsWildcard(packet) || body.Items is not [var trace,
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [
                            Expr.Variable handle, Expr.Variable data, var seed]
                        } parse
                    },
                        Expr.Call
                    {
                        Arguments: [Expr.Variable same, _, Expr.List
                        {
                            Items: [Expr.Variable head], Tail: Expr.Variable tail
                        }]
                    } next]
                    || !Names(packet, result) || handle.Name != channel.Name || data.Name != packet.Name
                    || same.Name != state.Name || head.Name != result.Name || tail.Name != pending.Name
                    || !TryResolveOrdinaryCallTarget(parse, out _) || !TryFoldSourceConstant(seed, out var initial) || !Edge(next)
                    || ReadColumnList(trace, 1, 1) is not { } inspect || !MatchesVariables(inspect.Values, packet))
                {
                    return false;
                }

                triples.Emit = () =>
                {
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitAtomTest(1, key.Name, skip.Label);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    EmitSavedTupleField(
                        XRegisterTag,
                        0,
                        2,
                        packetSlot
                    );
                    owner.instructions.WriteByte(RemoveMessage);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, packetSlot), null, 1);
                    owner.EmitConstant(inspect.Prefix[0], 0);
                    var at = EmitBranchCall(inspect.Call, location);
                    ReloadOutgoingY(packetSlot, 1);
                    owner.EmitConstant(initial, 2);
                    EmitRangeTrim(3, 3);
                    ReloadOutgoingY(1, 0);
                    EmitBranchCall(parse, at);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    owner.Op(PutList, XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(2, 0);
                    Recur(3);
                };

                return true;
            }

            bool PlanPair(Atom key, Erlang.Pattern.Variable pid, Expr.Sequence body)
            {
                var branch = new CursorBlock { Incoming = true };
                table.Add(key, branch);
                flow.Place(branch);
                if (body.Items is [Expr.Call { Arguments: [Expr.Variable value, Expr.Variable socket, Expr.RecordAccess field] } send, Expr.Call next]
                    && Names(pid) && value.Name == pid.Name && socket.Name == channel.Name && Field(field)
                    && TryResolveOrdinaryCallTarget(send, out _) && Same(next))
                {
                    branch.Emit = () =>
                    {
                        owner.instructions.WriteByte(RemoveMessage);
                        owner.EmitTuplePart(
                            stateSlot,
                            field.Index,
                            2,
                            YRegisterTag
                        );
                        ReloadOutgoingY(channelSlot, 1);
                        EmitRangeTrim(3, 3);
                        EmitBranchCall(send, location);
                        Resume(3);
                    };

                    return true;
                }
                if (body.Items is [var trace, Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call fold }, var inspect,
                        var report, Expr.Receive
                    {
                        Timeout: Expr.Literal { Value: Integer delay }, After: Expr.Literal timeout,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom target }, Erlang.Pattern.Variable recipient]
                            }],
                            Body: Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: Expr.Literal reply } signal
                        }]
                    }]
                    && IsWildcard(pid) && Names(recipient, data) && recipient.Name == to.Name
                    && ReadColumnList(trace, 1, 0) is { } banner && Slice(
                        fold,
                        data,
                        inspect,
                        report
                    ) is { } terminal)
                {
                    var nested = new CursorBlock { Incoming = true };
                    var failed = new CursorBlock(() => owner.Op(LoopReceiveEnd, LabelTag, nested.Label)) { Incoming = true };
                    var expired = new CursorBlock { Incoming = true };
                    branch.Emit = () =>
                    {
                        owner.instructions.WriteByte(RemoveMessage);
                        EmptyTrace(banner, [packetSlot, channelSlot]);
                        SliceBody(terminal, channelSlot, true);
                    };
                    nested.Emit = () =>
                    {
                        owner.Op(LoopReceive, LabelTag, expired.Label);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitRecordTest(
                            failed.Label,
                            XRegisterTag,
                            0,
                            target,
                            2
                        );
                        owner.instructions.WriteByte(RemoveMessage);
                        owner.EmitTuplePart(0, 1, 0);
                        owner.EmitConstant(reply.Value, 1);
                        EmitMessageSource(signal, location);
                        owner.EmitFrameReturn(frame);
                    };
                    expired.Emit = () =>
                    {
                        owner.Op(WaitTimeout, LabelTag, nested.Label);
                        owner.LiteralOperand(delay);
                        owner.instructions.WriteByte(ReceiveTimeout);
                        owner.EmitConstant(timeout.Value, 0);
                        owner.EmitFrameReturn(frame);
                    };
                    flow.Place(nested);
                    flow.Place(failed);
                    flow.Place(expired);

                    return true;
                }
                if (!Names(pid))
                {
                    return false;
                }
                if (body.Items is [var initial, Expr.If
                    {
                        Clauses: [
                        { Guard: var guard, Body: Expr.Literal },
                        {
                            Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable source, Value: Expr.Call reverse }, var debug, var log]
                            }
                        }]
                    },
                        Expr.Call close, Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable caller, Right: Expr.Literal response } ack]
                    && caller.Name == pid.Name && MatchesVariables(close.Arguments, channel) && TryResolveOrdinaryCallTarget(close, out _)
                    && Empty(guard, true) && ReadColumnList(initial, 1, 0) is { } start
                    && Slice(
                        reverse,
                        source,
                        debug,
                        log,
                        recipient: pid
                    ) is { } finish)
                {
                    var join = new CursorBlock { Incoming = true };
                    branch.Emit = () =>
                    {
                        Take();
                        EmptyTrace(start);
                        owner.Op(ExactNotEqualTest, LabelTag, join.Label);
                        owner.EmitTypedRegister(pendingSlot, ProperListTypeBits, registerTag: YRegisterTag);
                        owner.LiteralOperand(Nil.Value);
                        SliceBody(finish, pendingSlot, true);
                    };
                    join.Emit = () =>
                    {
                        ReloadOutgoingY(channelSlot, 0);
                        owner.MoveRegister(
                            YRegisterTag,
                            packetSlot,
                            YRegisterTag,
                            stateSlot
                        );
                        EmitRangeTrim(frame - 1, 1);
                        var at = EmitBranchCall(close, location);
                        owner.EmitConstant(response.Value, 1);
                        ReloadOutgoingY(0, 0);
                        EmitMessageSource(ack, at);
                        owner.EmitFrameReturn(1);
                    };
                    flow.Place(join);

                    return true;
                }

                return PlanDrain(body, pid, branch) || PlanDeferred(body, pid, branch);
            }

            void Take()
            {
                SaveOutgoingX(0, packetSlot);
                owner.instructions.WriteByte(RemoveMessage);
            }

            bool Empty(Expr? guard, bool equal) => guard is Expr.Binary
            {
                Left: Expr.Variable input,
                Right: Expr.List { Items.Count: 0, Tail: null }
            } op && input.Name == pending.Name
                && (equal ? op.Operator is ErlangOperators.ExactEqual or ErlangOperators.NumericEqual
                    : op.Operator is ErlangOperators.ExactNotEqual or ErlangOperators.NumericNotEqual);

            void TestEmpty(CursorBlock other)
            {
                owner.Op(IsNil, LabelTag, other.Label);
                owner.EmitTypedRegister(pendingSlot, ProperListTypeBits, registerTag: YRegisterTag);
            }

            void SetMinimum(Integer value)
            {
                if (TermOrderLowerBound(value) is long n)
                {
                    minimum = Math.Min(minimum, n);
                }
            }

            void ReturnSlice(
                BufferedSlice slice,
                int slot,
                Expr.Binary deliver,
                Term key,
                bool drop
            )
            {
                SliceBody(slice, slot, drop);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(key);
                owner.Operand(YRegisterTag, slot);
                ReloadOutgoingY(packetSlot, 0);
                owner.EmitSlotKills([slot, packetSlot]);
                EmitMessageSource(deliver, location);
            }

            bool PlanDrain(Expr.Sequence body, Erlang.Pattern.Variable pid, CursorBlock branch)
            {
                if (body.Items is not [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable updated, Value: Expr.Case
                        {
                            Value: Expr.Variable queue,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null }],
                                Body: Expr.Sequence
                                {
                                    Items: [var trace,
                                    Expr.Call
                                    {
                                        DynamicRemote: false, Module: ErlangModuleNames.Module, Arguments: [
                                        var intervalValue, Expr.Call self, Expr.Tuple { Items: [var key, Expr.Variable requested] }]
                                    } start,
                                    Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                                Left: Expr.RecordAccess first, Right: Expr.Literal { Value: Atom yes }
                                            },
                                            Body: Expr.RecordUpdate
                                            {
                                                Fields: [
                                                    {
                                                        Index: var field, Value: Expr.Binary
                                                        {
                                                            Operator: ErlangOperators.Minus, Left: Expr.RecordAccess value,
                                                            Right: Expr.Literal { Value: Integer delta }
                                                        } arithmetic
                                                    }]
                                            } change
                                        },
                                        {
                                            Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                                Left: Expr.RecordAccess second, Right: Expr.Literal { Value: Atom no }
                                            },
                                            Body: Expr.Variable original
                                        }]
                                    } choice]
                                }
                            },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call reverse }, Expr.Match measure, var debug, var report,
                                    Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable to,
                                        Right: Expr.Tuple { Items: [Expr.Literal token, Expr.Variable delivered] }
                                    } send,
                                    Expr.RecordUpdate { Fields: [{ Index: var position, Value: Expr.Literal { Value: Integer reset } }] } replace]
                                }
                            }]
                        }
                    },
                        Expr.Call { Arguments: [Expr.Variable result, _, Expr.List { Items.Count: 0, Tail: null }] } next]
                    || !Names(pid, updated) || result.Name != updated.Name || queue.Name != pending.Name || !IsWildcard(any)
                    || ReadColumnList(trace, 1, 0) is not { } inspect || !IsReceiverSelf(self) || requested.Name != pid.Name
                    || !TryFoldSourceConstant(intervalValue, out var delay) || !TryFoldSourceConstant(key, out var trigger)
                    || !Field(first) || !Field(second) || first.Index != second.Index || CompareAtoms(yes, no) <= 0
                    || !Update(change) || !Field(value) || field != value.Index || original.Name != state.Name
                    || counter != -1 && counter != field || !Update(replace) || position != offset || TermOrderLowerBound(reset) is null
                    || to.Name != pid.Name || delivered.Name != data.Name
                    || Slice(
                        reverse,
                        data,
                        debug,
                        report,
                        measure,
                        pid
                    ) is not { Count: { } length } slice
                    || !Names(
                        pid,
                        updated,
                        data,
                        length
                    ) || !Edge(next))
                {
                    return false;
                }

                counter = field;
                seededCounter = true;
                SetMinimum(reset);
                var modify = new CursorBlock { Incoming = true };
                var keep = new CursorBlock { Incoming = true };
                var nonempty = new CursorBlock { Incoming = true };
                var join = new CursorBlock { Incoming = true };
                var fail = new CursorBlock(() =>
                {
                    if (choice.SourceLine > 0)
                    {
                        owner.EmitLine(new(choice.PreprocessorFile ?? location.File, choice.SourceLine));
                    }
                    owner.instructions.WriteByte(IfEnd);
                })
                { Incoming = true };
                branch.Emit = () =>
                {
                    Take();
                    TestEmpty(nonempty);
                    EmptyTrace(inspect, [pendingSlot]);
                    EmitOwnedRecordHeap(3, 0);
                    EmitReceiverSelf(1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 2);
                    owner.LiteralOperand(trigger);
                    owner.Operand(YRegisterTag, packetSlot);
                    owner.EmitSlotKills([packetSlot]);
                    owner.EmitConstant(delay, 0);
                    EmitBranchCall(start, location);
                    owner.EmitTuplePart(
                        stateSlot,
                        first.Index,
                        0,
                        YRegisterTag
                    );
                    owner.EmitMembershipSelect(0, fail.Label, [(no, keep.Label), (yes, modify.Label)]);
                };
                modify.Emit = () =>
                {
                    owner.EmitTuplePart(
                        stateSlot,
                        field,
                        0,
                        YRegisterTag
                    );
                    var at = location;
                    owner.EmitArithmeticLine(arithmetic.SourceLine, ref at);
                    EmitCheckedArithmetic(arithmetic.Operator, 1);
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                    owner.LiteralOperand(delta);
                    owner.Operand(XRegisterTag, 0);
                    Write(
                        field,
                        stateSlot,
                        0,
                        1,
                        true,
                        () => owner.EmitTypedRegister(0, IntegerTypeBits)
                    );
                    JumpTo(join.Label);
                };
                keep.Emit = () =>
                {
                    ReloadOutgoingY(stateSlot, 0);
                    JumpTo(join.Label);
                };
                nonempty.Emit = () =>
                {
                    ReturnSlice(
                        slice,
                        1,
                        send,
                        token.Value,
                        false
                    );
                    Write(
                        position,
                        stateSlot,
                        0,
                        0,
                        true,
                        () => owner.LiteralOperand(reset)
                    );
                };
                join.Emit = () =>
                {
                    owner.EmitConstant(Nil.Value, 2);
                    ReloadOutgoingY(channelSlot, 1);
                    Recur(frame);
                };
                flow.Place(modify);
                flow.Place(keep);
                flow.Place(nonempty);
                flow.Place(join);
                flow.Fail(fail);

                return true;
            }

            bool PlanDeferred(Expr.Sequence body, Erlang.Pattern.Variable pid, CursorBlock branch)
            {
                if (body.Items is not [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable saved, Value: Expr.Case
                        {
                            Value: Expr.Variable prior, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Sequence
                                {
                                    Items: [
                                var trace, Expr.If
                                    {
                                        Clauses: [{ Guard: var guard, Body: var effect },
                                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal }]
                                    },
                                Expr.RecordUpdate { Fields: [{ Index: var field, Value: Expr.Literal { Value: Integer seed } }] } change]
                                }
                            },
                            { Guard: null, Patterns: [var miss], Body: Expr.Variable original }]
                        }
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable remainder, Erlang.Pattern.Variable position] },
                        Value: Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.IsProcessAlive } alive, Clauses: [
                            {
                                Guard: var nonempty, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } yes }],
                                Body: Expr.Sequence
                                {
                                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call reverse },
                                        Expr.Match size, var inspect, var report,
                                        Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable target,
                                        Right: Expr.Tuple { Items: [Expr.Literal key, Expr.Variable payload] }
                                    } send,
                                        Expr.Tuple { Items: [Expr.List { Items.Count: 0, Tail: null }, Expr.Literal { Value: Integer reset }] }]
                                }
                            },
                            {
                                Guard: var empty, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                Body: Expr.Sequence
                                {
                                    Items: [var banner, Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send,
                                        Left: Expr.Variable recipient, Right: var message
                                    } deliver, Expr.Tuple
                                    {
                                        Items: [
                                            Expr.List { Items.Count: 0, Tail: null }, Expr.Literal { Value: Integer initial }]
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } no }],
                                Body: Expr.Tuple { Items: [Expr.Variable retained, Expr.RecordAccess read] }
                            }]
                        } choice
                    },
                        Expr.Call
                    {
                        Arguments: [Expr.RecordUpdate { Fields: [{ Index: var index, Value: Expr.Variable value }] } update,
                            _, Expr.Variable queue]
                    } next]
                    || prior.Name != state.Name || original.Name != state.Name || !IsWildcard(miss)
                    || tuple.Items.Count != width || tuple.Items[0] is not Erlang.Pattern.Literal { Value: Atom tag } || tag.Name != projection.Name
                    || !Update(change) || field <= 0 || field >= width || counter != -1 && counter != field || field == offset
                    || !Empty(guard, true) || ReadColumnList(trace, 1, 0) is not { } start || Forward(effect) is not { } forward
                    || !owner.ResolvesErlangBif(alive) || !MatchesVariables(alive.Arguments, pid) || !Empty(nonempty, false) || !Empty(empty, true)
                    || target.Name != pid.Name || recipient.Name != pid.Name || payload.Name != data.Name || !TryFoldSourceConstant(message, out var reply)
                    || ReadColumnList(banner, 1, 0) is not { } print || Slice(
                        reverse,
                        data,
                        inspect,
                        report,
                        size,
                        pid
                    ) is not { Count: { } n } slice
                    || !Names(
                        pid,
                        saved,
                        remainder,
                        position,
                        data,
                        n
                    ) || !Field(read, saved) || read.Index != offset || index != offset
                    || !Update(update, saved) || value.Name != position.Name || retained.Name != pending.Name || queue.Name != remainder.Name
                    || TermOrderLowerBound(reset) is null || TermOrderLowerBound(initial) is null || !Edge(next))
                {
                    return false;
                }

                var tests = new List<(int Index, Term Value)>();
                for (int i = 1; i < width; ++i)
                {
                    if (tuple.Items[i] is Erlang.Pattern.Literal check)
                    {
                        tests.Add((i, check.Value));
                    }
                    else if (!IsWildcard(tuple.Items[i]))
                    {
                        return false;
                    }
                }
                if (tests.Count == 0)
                {
                    return false;
                }
                counter = field;
                SetMinimum(reset);
                SetMinimum(initial);
                var assign = new CursorBlock { Incoming = true };
                var unchanged = new CursorBlock { Incoming = true };
                var observe = new CursorBlock { Incoming = true };
                var handle = new CursorBlock { Incoming = true };
                var pendingData = new CursorBlock { Incoming = true };
                var ignored = new CursorBlock { Incoming = true };
                var join = new CursorBlock { Incoming = true };
                var failure = new CursorBlock(() => EmitCaseEnd(CaseSourceLocation(choice))) { Incoming = true };
                branch.Emit = () =>
                {
                    Take();
                    foreach (var (column, atom) in tests)
                    {
                        owner.EmitTuplePart(
                            stateSlot,
                            column,
                            0,
                            YRegisterTag
                        );
                        owner.Op(ExactEqualTest, LabelTag, unchanged.Label);
                        if (column == counter || column == offset)
                        {
                            owner.EmitTypedRegister(0, IntegerTypeBits, column == offset ? minimum : null);
                        }
                        else
                        {
                            owner.Operand(XRegisterTag, 0);
                        }
                        owner.LiteralOperand(atom);
                    }
                    EmptyTrace(start);
                    TestEmpty(assign);
                    forward();
                };
                assign.Emit = () =>
                {
                    Write(
                        field,
                        stateSlot,
                        0,
                        0,
                        false,
                        () => owner.LiteralOperand(seed)
                    );
                    SaveOutgoingX(0, 1);
                    JumpTo(observe.Label);
                };
                unchanged.Emit = () => owner.MoveRegister(
                    YRegisterTag,
                    stateSlot,
                    YRegisterTag,
                    1
                );
                observe.Emit = () =>
                {
                    ReloadOutgoingY(packetSlot, 0);
                    EmitBranchCall(alive with { Module = ErlangModuleNames.Module }, location);
                    owner.EmitMembershipSelect(0, failure.Label, [(no, ignored.Label), (yes, handle.Label)]);
                };
                handle.Emit = () =>
                {
                    TestEmpty(pendingData);
                    EmptyTrace(print, [pendingSlot, stateSlot]);
                    owner.EmitConstant(reply, 1);
                    ReloadOutgoingY(packetSlot, 0);
                    owner.EmitSlotKills([packetSlot]);
                    EmitMessageSource(deliver, location);
                    Reset(initial);
                };
                pendingData.Emit = () =>
                {
                    ReturnSlice(
                        slice,
                        0,
                        send,
                        key.Value,
                        true
                    );
                    Reset(reset);
                };
                ignored.Emit = () =>
                {
                    owner.EmitTuplePart(
                        1,
                        index,
                        0,
                        YRegisterTag
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(pendingSlot, 0);
                };
                join.Emit = () =>
                {
                    Write(
                        offset,
                        1,
                        1,
                        2,
                        false,
                        () => owner.EmitTypedRegister(1, IntegerTypeBits, minimum)
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        0
                    );
                    ReloadOutgoingY(channelSlot, 1);
                    Recur(frame);
                };
                flow.Place(assign);
                flow.Place(unchanged);
                flow.Place(observe);
                flow.Place(handle);
                flow.Place(pendingData);
                flow.Place(ignored);
                flow.Place(join);
                flow.Fail(failure);

                return true;

                void Reset(Integer number)
                {
                    owner.EmitConstant(number, 1);
                    owner.EmitConstant(Nil.Value, 0);
                    JumpTo(join.Label);
                }
            }
        }
    }
}
