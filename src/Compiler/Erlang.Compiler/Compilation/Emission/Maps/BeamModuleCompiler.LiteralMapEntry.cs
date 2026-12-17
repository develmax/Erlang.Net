using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LiteralMapColumn(Atom Key, Term? Expected, LiteralMapColumn[]? Nested);

        private static LiteralMapColumn[]? ReadLiteralMapColumns(MapPattern pattern)
        {
            var fields = new SortedDictionary<Atom, LiteralMapColumn>(MapKeyOrder);
            foreach (var field in pattern.Fields)
            {
                if (field.Key is not Expr.Literal { Value: Atom key } || fields.ContainsKey(key))
                {
                    return null;
                }
                if (field.Value is Erlang.Pattern.Literal { Value: Atom or Integer } expected)
                {
                    fields.Add(key, new(key, expected.Value, null));
                }
                else if (field.Value is MapPattern nested && ReadLiteralMapColumns(nested) is { } columns)
                {
                    fields.Add(key, new(key, null, columns));
                }
                else
                {
                    return null;
                }
            }

            return fields.Count > 0 ? fields.Values.ToArray() : null;
        }

        private static int LiteralMapWidth(LiteralMapColumn[] fields) =>
            fields.Length + fields.Max(field => field.Nested is null ? 0 : LiteralMapWidth(field.Nested));

        private void EmitLiteralMapColumns(
            LiteralMapColumn[] fields,
            int source,
            int available,
            int reject,
            bool preserveSource
        )
        {
            // Combine independent extractions as in beam_block. A case
            // selector may die in the extraction; an entry parameter must
            // remain available if a later test jumps to func_info.
            int next = available;
            var targets = new (Atom Key, int Tag, int Register)[fields.Length];
            for (int i = fields.Length - 1; i >= 0; i--)
            {
                int target = !preserveSource && i == fields.Length - 1 ? source : next++;
                targets[i] = (fields[i].Key, XRegisterTag, target);
            }
            EmitMapTest(source, reject);
            EmitKnownMapFields(
                XRegisterTag,
                source,
                reject,
                targets
            );
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].Nested is { } nested)
                {
                    EmitLiteralMapColumns(
                        nested,
                        targets[i].Register,
                        next,
                        reject,
                        false
                    );
                }
                else
                {
                    EmitColumnComparison(targets[i].Register, fields[i].Expected!, reject);
                }
            }
        }

        private sealed record WatchedField(
            int Index,
            Term? Literal,
            int Slot,
            bool Reference
        );

        // A receive can cross a marker only if success requires the fresh
        // reference. Project tested fields together and sink the payload until
        // all the literals and previously bound variables have matched.
        private static WatchedField[]? ReadWatchedFields(
            Erlang.Pattern.Tuple tuple,
            Dictionary<string, int> slots,
            string? reference,
            string? payload,
            int start
        )
        {
            var fields = new List<WatchedField>();
            bool projected = false;
            for (int index = start; index < tuple.Items.Count; index++)
            {
                switch (tuple.Items[index])
                {
                    case Erlang.Pattern.Literal literal:
                        fields.Add(new(
                            index,
                            literal.Value,
                            -1,
                            false
                        ));
                        break;
                    case Erlang.Pattern.Variable ignored when IsWildcard(ignored):
                        break;
                    case Erlang.Pattern.Variable name when slots.TryGetValue(name.Name, out int slot):
                        fields.Add(new(
                            index,
                            null,
                            slot,
                            name.Name == reference
                        ));
                        break;
                    case Erlang.Pattern.Variable result when result.Name == payload && !projected:
                        projected = true;
                        break;
                    default:
                        return null;
                }
            }

            return fields.Count >= FirstReservedXRegister || projected != (payload is not null)
                || reference is not null && !fields.Any(field => field.Reference) ? null : fields.ToArray();
        }

        private void EmitWatchedFields(WatchedField[] fields, int skip, bool keepTuple)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                owner.EmitTuplePart(0, fields[i].Index, Register(i));
            }

            foreach (int index in Enumerable.Range(0, fields.Length).OrderBy(i => fields[i].Literal is null))
            {
                var field = fields[index];
                if (field.Literal is { } value)
                {
                    EmitColumnComparison(Register(index), value, skip);
                }
                else
                {
                    EmitReceiveCompare(
                        Register(index),
                        field.Slot,
                        skip,
                        field.Reference
                    );
                }
            }

            int Register(int index) => !keepTuple && index == fields.Length - 1 ? 0 : index + 1;
        }

        private bool TryEmitMapMonitorWait(LiteralMapColumn[] columns, int failure, Expr body)
        {
            if (!owner.ReceiveOptimizationEnabled || body is not Expr.Case
                {
                    Value: Expr.Call lookup, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal absent], Body: var alternative
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable target],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable reference,
                                Value: Expr.Call
                                {
                                    Function: AutoImportNames.Monitor, DynamicRemote: false,
                                    Arguments: [Expr.Literal kind, Expr.Variable monitored]
                                } monitor
                            },
                                    Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable receiver, Right: var message } send,
                                    Expr.Receive
                            {
                                Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                                        } tuple], Body: var answer
                                    }]
                            } waitFor
                                ]
                        }
                    }]
                }
                || !DistinctBindings(target, reference) || target.Name != monitored.Name || target.Name != receiver.Name
                || !owner.ResolvesErlangBif(monitor) || ReadEntryCall(lookup, []) is not { } read
                || !TryFoldSourceConstant(alternative, out var bypass) || !TryFoldSourceConstant(message, out var sent)
                || !TryFoldSourceConstant(answer, out var returned))
            {
                return false;
            }

            Term? expired = null;
            if (waitFor.Timeout is not null && (waitFor.Timeout is not Expr.Literal { Value: Integer timeout }
                || timeout.Value < 0 || waitFor.After is null || !TryFoldSourceConstant(waitFor.After, out expired)))
            {
                return false;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [reference.Name] = 0, [target.Name] = 1 };
            if (ReadWatchedFields(
                tuple,
                slots,
                reference.Name,
                null,
                1
            ) is not { } fields)
            {
                return false;
            }

            int active = Label();
            int scan = Label();
            int skip = Label();
            int wait = Label();
            EmitLiteralMapColumns(
                columns,
                0,
                1,
                failure,
                true
            );
            EmitGeneralFrame(0, slots: 2);
            EmitEntryCall(read);
            SaveOutgoingX(0, 1);
            EmitColumnComparison(0, absent.Value, active);
            owner.EmitConstant(bypass, 0);
            owner.EmitFrameReturn(2);
            Mark(active);
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(kind.Value, 0);
            var at = EmitBranchCall(monitor, CallLocation(lookup, location));
            owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 0);
            owner.EmitConstant(sent, 1);
            EmitMessageSource(send, at);
            owner.Op(ReceiveMarkerUse, YRegisterTag, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            EmitWatchedFields(fields, skip, false);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(returned, 0);
            owner.EmitFrameReturn(2);
            if (expired is null)
            {
                EmitWaitEdges(scan, skip, wait);
            }
            else
            {
                Mark(skip);
                owner.Op(LoopReceiveEnd, LabelTag, scan);
                Mark(wait);
                if (waitFor.Timeout is Expr.Literal { Value: Integer delay } && !delay.Value.IsZero)
                {
                    owner.Op(WaitTimeout, LabelTag, scan);
                    owner.LiteralOperand(delay);
                }

                owner.instructions.WriteByte(ReceiveTimeout);
                owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
                owner.EmitConstant(expired, 0);
                owner.EmitFrameReturn(2);
            }

            return true;
        }

        private bool TryEmitMapSpawnWait(
            LiteralMapColumn[] columns,
            int failure,
            Erlang.Pattern.Variable config,
            Expr body
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable parent, Value: Expr.Call self },
                        Expr.Case
                    {
                        Value: Expr.Call lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal absent],
                            Body: Expr.Sequence
                            {
                                Items: [
                                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable worker, Erlang.Pattern.Variable reference] },
                                    Value: Expr.Call
                                    {
                                        DynamicRemote: false, Function: AutoImportNames.SpawnOpt,
                                        Arguments: [Expr.Fun { SelfName: null } callback, var options]
                                    } spawn
                                } match,
                                            Expr.Receive { Timeout: null, Clauses.Count: 2 } receive]
                            }
                        },
                        { Guard: null, Patterns: [var other], Body: var alternative }]
                    }]
                }
                || !IsReceiverSelf(self) || !IsWildcard(other) || !owner.ResolvesErlangBif(spawn)
                || ReadEntryCall(lookup, []) is not { } read
                || !TryFoldSourceConstant(options, out var flags) || !TryFoldSourceConstant(alternative, out var bypass)
                || receive.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple longer],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom rejected }, Expr.Variable detail] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple shorter],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Call { Function: AutoImportNames.Demonitor, Arguments: [Expr.Variable token], DynamicRemote: false } release,
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom accepted }, Expr.Variable result] }]
                    }
                }]
                || longer.Items.Count <= shorter.Items.Count || token.Name != reference.Name || result.Name != config.Name
                || !owner.ResolvesErlangBif(release)
                || !DistinctBindings(
                    config,
                    parent,
                    worker,
                    reference
                ) || detail.Name == config.Name || detail.Name == parent.Name)
            {
                return false;
            }

            var available = new Dictionary<string, Term>(StringComparer.Ordinal) { [config.Name] = Nil.Value, [parent.Name] = Nil.Value };
            var captures = ClosureCaptures.Capture(callback, available);
            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [worker.Name] = 1, [reference.Name] = 0, [config.Name] = 2 };
            if (captures.Count != 1 || !captures.ContainsKey(parent.Name)
                || ReadWatchedFields(
                    longer,
                    slots,
                    null,
                    detail.Name,
                    0
                ) is not { } tested
                || ReadWatchedFields(
                    shorter,
                    slots,
                    null,
                    null,
                    0
                ) is not { } ack)
            {
                return false;
            }

            // An acknowledgement can match without the new reference.
            // No receive marker is valid for the union of those arms.
            int index = Array.FindIndex(longer.Items.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == detail.Name);
            int scan = Label();
            int large = Label();
            int small = Label();
            int skip = Label();
            int wait = Label();
            int present = Label();
            int mismatch = Label();
            EmitLiteralMapColumns(
                columns,
                0,
                1,
                failure,
                true
            );
            EmitGeneralFrame(
                1,
                initializedByMoves: 2,
                slots: 3
            );
            SaveOutgoingX(0, 2);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(YRegisterTag, 1);
            EmitEntryCall(read);
            EmitColumnComparison(0, absent.Value, present);
            owner.instructions.WriteByte(TestHeap);
            owner.EmitClosureHeap(captures.Count, 0, 1);
            EmitStackBoundClosure(callback, new Dictionary<string, int> { [parent.Name] = 1 }, 0);
            owner.EmitConstant(flags, 1);
            owner.InitStackSlot(1);
            var at = EmitBranchCall(spawn, CallLocation(lookup, location));
            EmitTupleArityGuard(0, 2, mismatch);
            for (int field = 0; field < 2; field++)
            {
                owner.EmitTuplePart(
                    0,
                    field,
                    1 - field,
                    outputTag: YRegisterTag
                );
            }

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                shorter.Items.Count,
                small,
                longer.Items.Count,
                large,
                skip
            );
            Mark(large);
            EmitWatchedFields(tested, skip, true);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, index, 0);
            owner.instructions.WriteByte(RemoveMessage);
            EmitMessagePair(
                rejected,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(3);
            Mark(small);
            EmitWatchedFields(ack, skip, false);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            EmitBranchCall(release, at);
            EmitOwnedRecordHeap(3, 0);
            EmitMessagePair(
                accepted,
                YRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            EmitWaitEdges(scan, skip, wait);
            Mark(present);
            owner.EmitConstant(bypass, 0);
            owner.EmitFrameReturn(3);
            EmitColumnMatchFailure(
                mismatch,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitLiteralMapEntry(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Patterns: [var pattern], Guard: null, Body: var body }])
            {
                return false;
            }
            Erlang.Pattern.Variable? alias = null;
            if (pattern is AliasPattern pair && !TryReadPatternAlias(pair, out alias, out pattern))
            {
                return false;
            }
            if (pattern is not MapPattern map || ReadLiteralMapColumns(map) is not { } columns
                || LiteralMapWidth(columns) + 1 >= FirstReservedXRegister)
            {
                return false;
            }

            if (alias is null ? TryEmitMapMonitorWait(columns, failure, body)
                : TryEmitMapSpawnWait(
                    columns,
                    failure,
                    alias,
                    body
                ))
            {
                return true;
            }

            if (body is Expr.Sequence { Items: [Expr.Call { Arguments.Count: 0 } stop, Expr.Literal { Value: Atom result }] }
                && HasOrdinaryClosedTryTarget(stop) && ReturnsExpectedAtom(stop, result))
            {
                EmitLiteralMapColumns(
                    columns,
                    0,
                    1,
                    failure,
                    true
                );
                EmitPreparedTail(stop, location);

                return true;
            }

            if (alias is null || IsWildcard(alias) || body is not Expr.Case
                {
                    Value: Expr.Call { Arguments.Count: 0 } start,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                        Body: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable retained] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable returned
                    }
                    ]
                } || !DistinctBindings(alias, other) || other.Name != returned.Name
                || retained.Name != alias.Name || !HasOrdinaryClosedTryTarget(start))
            {
                return false;
            }

            int unchanged = Label();
            EmitLiteralMapColumns(
                columns,
                0,
                1,
                failure,
                true
            );
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            EmitBranchCall(start, location);
            owner.EmitAtomTest(0, accepted.Name, unchanged);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(unchanged);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
