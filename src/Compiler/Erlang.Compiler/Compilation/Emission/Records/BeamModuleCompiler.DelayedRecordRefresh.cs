using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetainedDispatchRow(
            EventRecord Message,
            EventRecord State,
            int Field,
            Expr.Call Effect,
            Expr.Call? Prepare,
            Expr.Call? Follow,
            Atom Reply
        );

        private RetainedDispatchRow? ReadRetainedDispatchRow(Clause clause)
        {
            if (clause is not { Guard: null, Patterns: [var eventPattern, var statePattern], Body: Expr.Sequence sequence }
                || ReadEventRecord(eventPattern) is not { Alias: null, Count: 2 or 3 } message
                || ReadEventRecord(statePattern) is not { Alias: { } alias, Fields.Count: 1 } state
                || message.Fields.Count != message.Count - 1 || message.Fields.ContainsKey(alias.Name)
                || message.Fields.Keys.Any(state.Fields.ContainsKey)
                || sequence.Items is not [Expr.Call effect, .., Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, Expr.Variable kept] }]
                || kept.Name != alias.Name || effect.Arguments.Count != message.Count
                || effect.Arguments[^1] is not Expr.Variable slot || !state.Fields.TryGetValue(slot.Name, out int field)
                || !TryResolveOrdinaryCallTarget(effect, out var target))
            {
                return null;
            }

            for (int index = 0; index < message.Count - 1; index++)
            {
                if (effect.Arguments[index] is not Expr.Variable input || !message.Fields.TryGetValue(input.Name, out int source)
                    || source != index + 1)
                {
                    return null;
                }
            }

            Expr.Call? prepare = null;
            Expr.Call? follow = null;
            if (sequence.Items.Count != 2)
            {
                if (message.Count != 2 || sequence.Items is not
                    [_, Expr.Call { Arguments: [Expr.Call { Arguments: [] } read, Expr.Variable saved] } continuation, _]
                    || !message.Fields.ContainsKey(saved.Name) || !TryResolveOrdinaryCallTarget(read, out var readModule)
                    || !TryResolveOrdinaryCallTarget(continuation, out var followModule))
                {
                    return null;
                }

                prepare = read with { Module = readModule };
                follow = continuation with { Module = followModule };
            }

            return new(
                message,
                state,
                field,
                effect with { Module = target },
                prepare,
                follow,
                reply
            );
        }

        private bool TryEmitRetainedDispatchRows(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count < 2)
            {
                return false;
            }

            var rows = new SortedDictionary<int, RetainedDispatchRow>();
            foreach (var clause in function.Clauses)
            {
                if (ReadRetainedDispatchRow(clause) is not { } row || !rows.TryAdd(row.Message.Count, row))
                {
                    return false;
                }
            }

            int failure = owner.nextLabel - 2;
            var branches = rows.Reverse().Select(item => (Width: item.Key, Row: item.Value, Entry: Label())).ToArray();
            owner.EmitTupleArityDispatch(failure, branches.Reverse().Select(row => (row.Width, row.Entry)).ToArray());
            foreach (var (width, row, entry) in branches)
            {
                Mark(entry);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, row.Message.Tag.Name, failure);
                EmitDetailRecordTest(
                    1,
                    row.State.Count,
                    row.State.Tag,
                    failure
                );
                int carried = row.Follow is null ? 0 : 1;
                EmitFrameAllocation(2, carried + 1);
                SaveOutgoingX(1, carried);
                owner.EmitTuplePart(1, row.Field, width - 1);
                if (carried > 0)
                {
                    EmitSavedTupleField(
                        XRegisterTag,
                        0,
                        1,
                        0
                    );
                    ReloadOutgoingY(0, 0);
                }
                else if (width == 2)
                {
                    owner.EmitTuplePart(0, 1, 0);
                }
                else
                {
                    owner.EmitTuplePart(0, 1, 1);
                    owner.EmitTuplePart(0, 2, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }

                var previous = EmitBranchCall(row.Effect, location);
                if (row.Follow is not null)
                {
                    previous = EmitBranchCall(row.Prepare!, previous);
                    ReloadOutgoingY(0, 1);
                    EmitRangeTrim(1, 1);
                    EmitBranchCall(row.Follow, previous);
                }

                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(row.Reply);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }

            return true;
        }

        private sealed record ConvertedTick(
            Expr.Call Read,
            Expr.Call Convert,
            Term Input,
            Term Output
        );

        private ConvertedTick? ReadConvertedTick(Expr expression)
        {
            if (expression is not Expr.Call
                {
                    Function: ErlangClockNames.Convert, Arguments: [Expr.Call { Arguments: [] } read, var from, var to]
                } conversion || !owner.ResolvesErlangBif(conversion)
                || !TryResolveOrdinaryCallTarget(read, out var module)
                || !TryFoldSourceConstant(from, out var input) || !TryFoldSourceConstant(to, out var output))
            {
                return null;
            }

            return new(
                read with { Module = module },
                conversion with { Module = ErlangModuleNames.Module },
                input,
                output
            );
        }

        private BeamSourceLocation EmitConvertedTick(ConvertedTick tick, BeamSourceLocation at)
        {
            var previous = EmitBranchCall(tick.Read, at);
            owner.EmitConstant(tick.Output, 2);
            owner.EmitConstant(tick.Input, 1);

            return EmitBranchCall(tick.Convert, previous);
        }

        private (Expr.Call Call, string Delay, Term Message)? ReadSelfSignal(Expr expression) =>
            expression is Expr.Call
            {
                Function: "send_after",
                Arguments: [Expr.Variable delay, Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, var value]
            } signal && owner.ResolvesErlangBif(signal) && owner.ResolvesErlangBif(self)
            && TryFoldSourceConstant(value, out var message)
                ? (signal with { Module = ErlangModuleNames.Module }, delay.Name, message) : null;

        private bool TryEmitDelayedRecordRefresh(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, var input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var time }, Expr.Call effect, var send,
                            Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom response }, Expr.RecordUpdate
                            {
                                Value: Expr.Variable target, Fields: [{ Value: Expr.Variable updateValue } change]
                            } update]
                        }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.Variable state],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom fallback }, Expr.Variable same] }
                } other
                ] || !HasUnconditionalParameters(other) || IsWildcard(state) || same.Name != state.Name
                || ReadEventRecord(input) is not { Alias: { } alias } record || target.Name != alias.Name
                || record.Tag.Name != update.Name || record.Count != update.Arity || update.Arity >= RecordUpdateArityLimit
                || change.Index <= 0 || change.Index >= update.Arity || !DistinctBindings(alias, saved)
                || record.Fields.ContainsKey(saved.Name) || updateValue.Name != saved.Name
                || ReadConvertedTick(time) is not { } tick || ReadSelfSignal(send) is not { } signal
                || !record.Fields.TryGetValue(signal.Delay, out int delay)
                || !TryResolveOrdinaryCallTarget(effect, out var module)
                || effect.Arguments.Count is 0 or >= FirstReservedXRegister)
            {
                return false;
            }

            var projections = new List<int>();
            foreach (var argument in effect.Arguments)
            {
                if (argument is not Expr.Variable variable || !record.Fields.TryGetValue(variable.Name, out int position))
                {
                    return false;
                }

                projections.Add(position);
            }

            int skip = Label();
            owner.EmitAtomTest(0, key.Name, skip);
            EmitDetailRecordTest(
                1,
                record.Count,
                record.Tag,
                skip
            );
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            var previous = EmitConvertedTick(tick, location);
            for (int index = 0; index < projections.Count; index++)
            {
                owner.EmitTuplePart(
                    1,
                    projections[index],
                    index + 1,
                    YRegisterTag
                );
            }

            SaveOutgoingX(0, 0);
            for (int index = 0; index < projections.Count; index++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    index + 1,
                    XRegisterTag,
                    index
                );
            }

            previous = EmitBranchCall(effect with { Module = module }, previous);
            EmitReceiverSelf(1);
            owner.EmitTuplePart(
                1,
                delay,
                0,
                YRegisterTag
            );
            owner.EmitConstant(signal.Message, 2);
            EmitBranchCall(signal.Call, previous);
            EmitOwnedRecordHeap(record.Count + 1 + 3, 0);
            EmitOwnedRecordUpdate(
                record.Count,
                YRegisterTag,
                1,
                0,
                [(change.Index, YRegisterTag, 0, null)],
                operandType: IntegerTypeBits
            );
            EmitTaggedValue(response, 0, 0);
            owner.EmitFrameReturn(2);
            Mark(skip);
            EmitOwnedRecordHeap(3, 2);
            EmitTaggedValue(fallback, 1, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitDelayedRecordStartup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable argument] }], Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Function: AutoImportNames.Put, Arguments: [var key, Expr.Variable putValue] } put,
                        Expr.Call { Function: AutoImportNames.ProcessFlag, Arguments: [var flag, var setting] } process,
                        Expr.Match { Pattern: Erlang.Pattern.Variable resource, Value: Expr.Call create },
                        Expr.Match { Pattern: Erlang.Pattern.Variable interval, Value: Expr.Call { Arguments: [] } getInterval },
                        var send,
                        ..,
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, var product] }
                    ]
                    } sequence
                }] || (product is Expr.RecordConstruction { Wildcard: null } creation ? RecordExpressions.Create(creation) : product)
                    is not Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom tag }, Expr.Variable first, var time, Expr.Variable last]
                    }
                || !DistinctBindings(argument, resource, interval) || !owner.ResolvesErlangBif(put)
                || putValue.Name != argument.Name || !owner.ResolvesErlangBif(process)
                || !TryFoldSourceConstant(key, out var dictionaryKey) || !TryFoldSourceConstant(flag, out var option)
                || !TryFoldSourceConstant(setting, out var value) || !MatchesVariables(create.Arguments, argument)
                || !TryResolveOrdinaryCallTarget(create, out var module) || !TryResolveOrdinaryCallTarget(getInterval, out var service)
                || ReadSelfSignal(send) is not { } signal || signal.Delay != interval.Name || first.Name != resource.Name
                || last.Name != interval.Name || ReadConvertedTick(time) is not { } tick)
            {
                return false;
            }

            var effects = new List<(Expr.Call Call, Term Argument)>();
            foreach (var operation in sequence.Items.Skip(5).SkipLast(1))
            {
                if (operation is not Expr.Call { Function: ErlangClockNames.SystemTime, Arguments: [var unit] } read
                    || !owner.ResolvesErlangBif(read) || !TryFoldSourceConstant(unit, out var constant))
                {
                    return false;
                }

                effects.Add((read with { Module = ErlangModuleNames.Module }, constant));
            }

            int failure = owner.nextLabel - 2;
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(dictionaryKey, 0);
            var previous = EmitBranchCall(put with { Module = ErlangModuleNames.Module }, location);
            owner.EmitConstant(value, 1);
            owner.EmitConstant(option, 0);
            previous = EmitBranchCall(process with { Module = ErlangModuleNames.Module }, previous);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            previous = EmitBranchCall(create with { Module = module }, previous);
            SaveOutgoingX(0, 1);
            previous = EmitBranchCall(getInterval with { Module = service }, previous);
            EmitReceiverSelf(1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(signal.Message, 2);
            previous = EmitBranchCall(signal.Call, previous);
            foreach (var (call, constant) in effects)
            {
                owner.EmitConstant(constant, 0);
                previous = EmitBranchCall(call, previous);
            }

            EmitConvertedTick(tick, previous);
            EmitOwnedRecordHeap(5 + 3, 1);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitTaggedValue(reply, 0, 0);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
