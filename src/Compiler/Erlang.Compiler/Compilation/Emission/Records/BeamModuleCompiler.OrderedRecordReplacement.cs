using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OrderedReplacement(Expr.Call? Remove, Expr.Call Write, Expr.Call Insert);

        private bool TryEmitOrderedRecordReplacement(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom eventTag }, var itemPattern] },
                        var statePattern
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable sequence,
                            Value: Expr.Tuple { Items: [Expr.Variable stamp, Expr.Call { Arguments: [var options] } generate] }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable changed,
                            Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable item, Fields: [{ Value: Expr.Variable identifier } identifierField]
                            } copy
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable final,
                            Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable callback, Expr.Variable store] } measure,
                                Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Variable limit], Guard: null,
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            var initialPop, var initialDelete,
                                            Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable nextOrder,
                                            Value: Expr.Call { Arguments: [Expr.Variable orderKey, Expr.Variable key, Expr.Variable smaller] } firstInsert
                                        },
                                            Expr.Match { Pattern: Erlang.Pattern.Variable nextStore, Value: Expr.Call firstWrite },
                                            Expr.RecordUpdate
                                        {
                                            Value: Expr.Variable initial, Fields: [
                                            { Value: Expr.Variable stored } dbField, { Value: Expr.Variable ordered } orderField
                                                ]
                                        } fullUpdate
                                        ]
                                    }
                                },
                                {
                                    Patterns: [Erlang.Pattern.Variable size], Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Greater, Left: Expr.Variable measured,
                                        Right: Expr.Literal { Value: Integer threshold }
                                    },
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            var otherPop,
                                            Expr.Match { Pattern: Erlang.Pattern.Variable existing, Value: Expr.Call read },
                                            Expr.Case
                                        {
                                            Value: Expr.Call { Arguments: [Expr.Variable previousItem, Expr.Variable context] } validate
                                        } validity
                                        ]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer baseValue }], Body: var empty }
                                ]
                            } decision
                        },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom response }, Expr.Variable returned] }
                    ]
                    }
                }] || !threshold.Equals(baseValue) || !threshold.Value.IsZero
                || ReadEventRecord(itemPattern) is not { Alias: { } original } product
                || ReadEventRecord(statePattern) is not { Alias: { } state } record
                || record.Count >= RecordUpdateArityLimit || product.Count >= RecordUpdateArityLimit
                || !record.Fields.TryGetValue(callback.Name, out int cbColumn) || !record.Fields.TryGetValue(store.Name, out int dbColumn)
                || !record.Fields.TryGetValue(limit.Name, out int boundColumn) || !record.Fields.TryGetValue(context.Name, out int contextColumn)
                || !product.Fields.TryGetValue(stamp.Name, out int stampColumn) || !product.Fields.TryGetValue(key.Name, out int keyColumn)
                || copy.Arity != product.Count || copy.Name != product.Tag.Name || item.Name != original.Name
                || identifierField.Index <= 0 || identifierField.Index >= product.Count || identifier.Name != sequence.Name
                || !TryFoldSourceConstant(options, out var mode) || !Resolve(ref generate) || !Resolve(ref measure)
                || !Resolve(ref firstInsert) || !Resolve(ref firstWrite) || !Resolve(ref read) || !Resolve(ref validate)
                || orderKey.Name != sequence.Name || stored.Name != nextStore.Name || ordered.Name != nextOrder.Name
                || initial.Name != state.Name || fullUpdate.Arity != record.Count || fullUpdate.Name != record.Tag.Name
                || dbField.Index <= 0 || dbField.Index >= orderField.Index || orderField.Index >= record.Count
                || size.Name != measured.Name || existing.Name != previousItem.Name || final.Name != returned.Name
                || !ReadBooleanBranches(validity, out var keep, out var drop))
            {
                return false;
            }

            var names = record.Fields.Keys.Concat(product.Fields.Keys)
                .Concat([state.Name, original.Name, sequence.Name, changed.Name, final.Name]).ToArray();
            if (names.Contains(VariableScopeNames.Wildcard) || names.Distinct(StringComparer.Ordinal).Count() != names.Length
                || !Fresh(size) || ReadPop(initialPop) is not { } full || ReadPop(otherPop) is not { } partial
                || !record.Fields.TryGetValue(full.Order, out int orderColumn) || partial.Order != full.Order
                || smaller.Name != full.Next.Name || !Fresh(
                    full.Item,
                    full.Next,
                    nextStore,
                    nextOrder
                )
                || !Fresh(
                    size,
                    partial.Item,
                    partial.Next,
                    existing
                )
                || ReadDelete(initialDelete, full.Item) is not { } remove || !Fresh(
                    full.Item,
                    full.Next,
                    nextOrder,
                    nextStore,
                    remove.Store
                )
                || !Takes(
                    firstWrite,
                    callback.Name,
                    remove.Store.Name,
                    key.Name,
                    changed.Name
                )
                || !Takes(
                    read,
                    callback.Name,
                    store.Name,
                    partial.Item.Name
                )
                || ReadReplacement(
                    keep,
                    full.Order,
                    [size, partial.Item, partial.Next, existing],
                    null
                ) is not { } retained
                || ReadReplacement(
                    drop,
                    partial.Next.Name,
                    [size, partial.Item, partial.Next, existing],
                    partial.Item
                ) is not { } evict
                || ReadReplacement(
                    empty,
                    full.Order,
                    [],
                    null
                ) is not { } seed)
            {
                return false;
            }

            // The first update must copy, even when the field value matches.
            // The copied product has no aliases before its sole consuming call
            // on each branch. Only that private copy can be updated in place.
            int failure = owner.nextLabel - 2;
            int notFull = Label();
            int current = Label();
            int expired = Label();
            int initialSize = Label();
            int badFirst = Label();
            int invalidBoolean = Label();
            int badSecond = Label();
            int invalidSize = Label();
            EmitDetailRecordTest(
                0,
                2,
                eventTag,
                failure
            );
            owner.EmitTuplePart(0, 1, 2);
            EmitDetailRecordTest(
                2,
                product.Count,
                product.Tag,
                failure
            );
            // The key remains live across both calls on every successor.
            // Record the entry projection before the independent state guard.
            owner.frameEntryTupleReads.Add((failure + 1, 2, keyColumn, 3));
            owner.EmitTuplePart(2, keyColumn, 3);
            EmitDetailRecordTest(
                1,
                record.Count,
                record.Tag,
                failure
            );
            EmitFrameAllocation(4, 10);
            EmitFrameInitialization(0, 7);
            for (int index = 3; index > 0; index--)
            {
                SaveOutgoingX(index, 10 - index);
            }

            owner.EmitConstant(mode, 0);
            var previous = EmitBranchCall(generate, location);
            EmitOwnedRecordHeap(product.Count + 1 + 3, 1);
            EmitSavedTupleField(
                YRegisterTag,
                8,
                stampColumn,
                6
            );
            owner.EmitTupleHeader(YRegisterTag, 2, 5);
            owner.Operand(YRegisterTag, 6);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordUpdate(
                product.Count,
                YRegisterTag,
                8,
                8,
                [(identifierField.Index, YRegisterTag, 5, null)],
                YRegisterTag,
                operandType: TupleTypeBits,
                forceCopy: true
            );
            EmitSavedTupleField(
                YRegisterTag,
                9,
                cbColumn,
                4
            );
            EmitSavedTupleField(
                YRegisterTag,
                9,
                dbColumn,
                3
            );
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 0);
            previous = EmitBranchCall(measure, previous);
            owner.EmitTuplePart(
                9,
                boundColumn,
                1,
                YRegisterTag
            );
            EmitSavedTupleField(
                YRegisterTag,
                9,
                orderColumn,
                2
            );
            owner.Op(ExactEqualTest, LabelTag, notFull);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);

            // On equality both the threshold and the old ordering are dead.
            // Move the reduced tree into the slot released by the timestamp.
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([6]);
            EmitRangeTrim(3, 7);
            previous = EmitBranchCall(full.Call, previous);
            owner.EmitTupleCheck(0, 3, badFirst);
            owner.EmitTuplePart(0, 1, 2);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                2,
                3
            );
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 6);
            ReloadOutgoingY(0, 0);
            previous = EmitBranchCall(remove.Call, previous);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 5);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            previous = EmitBranchCall(firstInsert, previous);
            ReloadOutgoingY(0, 4);
            for (int index = 1; index <= 3; index++)
            {
                ReloadOutgoingY(index, index);
            }

            SaveOutgoingX(0, 3);
            EmitRangeTrim(3, 2);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            previous = EmitBranchCall(firstWrite, previous);
            Reply(XRegisterTag, YRegisterTag);
            Mark(notFull);
            owner.Op(IsLess, LabelTag, initialSize);
            owner.LiteralOperand(threshold);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(partial.Call, previous);
            owner.EmitTupleCheck(0, 3, badSecond);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                1
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                2,
                0
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 0);
            previous = EmitBranchCall(read, previous);
            owner.EmitTuplePart(
                9,
                contextColumn,
                1,
                YRegisterTag
            );
            previous = EmitBranchCall(validate, previous);
            owner.EmitAtomSelection(
                0,
                invalidBoolean,
                ErlangBooleanAtoms.False,
                expired,
                ErlangBooleanAtoms.True,
                current
            );
            Mark(current);
            Replace(retained);
            Mark(expired);
            Replace(evict);
            Mark(initialSize);
            owner.Op(ExactEqualTest, LabelTag, invalidSize);
            owner.EmitTypedRegister(0, NumberTypeBits, upper: (long)threshold.Value);
            owner.LiteralOperand(baseValue);
            Replace(seed);
            EmitTaggedCallMatchFailure(
                full.Match,
                badFirst,
                CallLocation(full.Call, location),
                previous,
                forceLine: true
            );
            Mark(invalidBoolean);
            EmitCaseEnd(CaseSourceLocation(validity));
            EmitTaggedCallMatchFailure(
                partial.Match,
                badSecond,
                CallLocation(partial.Call, location),
                previous,
                forceLine: true
            );
            Mark(invalidSize);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            void Replace(OrderedReplacement replacement)
            {
                bool deletes = replacement.Remove is not null;
                int removed = deletes ? 3 : 0;
                if (replacement.Remove is { } deletion)
                {
                    ReloadOutgoingY(1, 2);
                    ReloadOutgoingY(3, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        3
                    );
                    EmitRangeTrim(3, 7);
                    ReloadOutgoingY(1, 0);
                    previous = EmitBranchCall(deletion, previous);
                }

                EmitOwnedRecordHeap(product.Count + 1, deletes ? 1 : 0);
                EmitOwnedRecordUpdate(
                    product.Count,
                    YRegisterTag,
                    8 - removed,
                    3,
                    [(stampColumn, YRegisterTag, 6 - removed, null)],
                    unique: true
                );
                if (deletes)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
                else
                {
                    ReloadOutgoingY(3, 1);
                }

                ReloadOutgoingY(7 - removed, 2);
                ReloadOutgoingY(4 - removed, 0);
                owner.EmitSlotKills(deletes ? [1, 3, 5] : [3, 4, 6, 8]);
                if (!deletes)
                {
                    EmitRangeTrim(2, 8);
                    removed = 2;
                }

                previous = EmitBranchCall(replacement.Write, previous);
                ReloadOutgoingY(5 - removed, 3);
                ReloadOutgoingY(7 - removed, 1);
                SaveOutgoingX(0, 8 - removed);
                ReloadOutgoingY(0, 2);
                EmitRangeTrim(8 - removed, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    0
                );
                previous = EmitBranchCall(replacement.Insert, previous);
                Reply(YRegisterTag, XRegisterTag);
            }

            void Reply(int dbTag, int orderTag)
            {
                EmitOwnedRecordHeap(record.Count + 1 + 3, 1);
                EmitOwnedRecordUpdate(
                    record.Count,
                    YRegisterTag,
                    1,
                    0,
                    [(dbField.Index, dbTag, 0, null), (orderField.Index, orderTag, 0, null)]
                );
                EmitTaggedValue(response, 0, 0);
                owner.EmitFrameReturn(2);
            }

            bool Resolve(ref Expr.Call call)
            {
                if (call is { Function: ErlangClockNames.UniqueInteger, Arguments.Count: 1 } && owner.ResolvesErlangBif(call))
                {
                    call = call with { Module = ErlangModuleNames.Module };

                    return true;
                }

                if (!TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return false;
                }

                call = call with { Module = module };

                return true;
            }

            bool Fresh(params Erlang.Pattern.Variable[] variables) =>
                DistinctBindings(variables) && variables.All(variable => !names.Contains(variable.Name));

            static bool Takes(Expr.Call call, params string[] values) =>
                call.Arguments.Select(input => (input as Expr.Variable)?.Name).SequenceEqual(values);

            (Expr.Match Match, Expr.Call Call, string Order, Erlang.Pattern.Variable Item, Erlang.Pattern.Variable Next)? ReadPop(Expr expression)
            {
                if (expression is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [var ignored, Erlang.Pattern.Variable old, Erlang.Pattern.Variable reduced]
                        },
                        Value: Expr.Call { Arguments: [Expr.Variable index] } pop
                    } match || !IsWildcard(ignored) || !Resolve(ref pop))
                {
                    return null;
                }

                return (match, pop, index.Name, old, reduced);
            }

            (Expr.Call Call, Erlang.Pattern.Variable Store)? ReadDelete(Expr expression, Erlang.Pattern.Variable old)
            {
                if (expression is not Expr.Match { Pattern: Erlang.Pattern.Variable reduced, Value: Expr.Call call }
                    || !Takes(
                        call,
                        callback.Name,
                        store.Name,
                        old.Name
                    ) || !Resolve(ref call))
                {
                    return null;
                }

                return (call, reduced);
            }

            OrderedReplacement? ReadReplacement(
                Expr expression,
                string order,
                Erlang.Pattern.Variable[] scope,
                Erlang.Pattern.Variable? old
            )
            {
                if (expression is not Expr.Sequence
                    {
                        Items: [..,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated,
                            Value: Expr.Call
                            {
                                Arguments: [
                                    Expr.Variable cb, Expr.Variable prior, Expr.Variable selected,
                                    Expr.RecordUpdate
                                {
                                    Value: Expr.Variable basis, Fields: [{ Value: Expr.Variable field } patch]
                                } restore
                                ]
                            } write
                        },
                        Expr.RecordUpdate
                        {
                            Value: Expr.Variable originalState,
                            Fields: [{ Value: Expr.Variable retainedStore } left, { Value: Expr.Call insert } right]
                        } result
                    ]
                    } body || body.Items.Count != (old is null ? 2 : 3) || cb.Name != callback.Name
                    || selected.Name != key.Name || basis.Name != changed.Name || restore.Name != product.Tag.Name
                    || restore.Arity != product.Count || patch.Index != stampColumn || field.Name != stamp.Name
                    || result.Name != record.Tag.Name || result.Arity != record.Count || originalState.Name != state.Name
                    || left.Index != dbField.Index || right.Index != orderField.Index || retainedStore.Name != updated.Name
                    || !Takes(
                        insert,
                        sequence.Name,
                        key.Name,
                        order
                    ) || !Resolve(ref insert) || !Resolve(ref write)
                    || !Fresh([.. scope, updated]))
                {
                    return null;
                }

                if (old is null)
                {
                    return prior.Name == store.Name ? new(null, write, insert) : null;
                }

                return ReadDelete(body.Items[0], old) is { } deleted && Fresh([.. scope, updated, deleted.Store])
                    && prior.Name == deleted.Store.Name ? new(deleted.Call, write, insert) : null;
            }
        }
    }
}
