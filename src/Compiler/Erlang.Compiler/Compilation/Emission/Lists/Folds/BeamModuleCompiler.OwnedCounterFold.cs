using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // An outer fold passes the state linearly through the inner one. The seed must
        // be a fresh heap object whose only use is this call. A literal record or a
        // second caller that can observe the old object rules out in-place updates.
        private long? ReadCounterSeed(FunctionDefinition function, Expr.RecordUpdate update, int counter)
        {
            long? seed = null;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (parent, call) =>
            {
                if (parent.Name == function.Name && parent.Arity == function.Arity)
                {
                    return true;
                }
                if (owner.IsDeclaredNative((parent.Name, parent.Arity)) || parent.IsInlineFailure
                    || !TryEmitStateRecordFold(parent, checkOnly: true)
                    || parent.Clauses[0] is not
                    {
                        Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple] }, _, _],
                        Body: Expr.Sequence { Items: [Expr.Match { Value: Expr.Call child }, _] }
                    } || !ReferenceEquals(child, call) || !HasTupleTag(tuple, out var tag)
                    || !ProvesStructuralValue(parent, 0, new RequiredList(
                        new RequiredTuple(
                            tuple.Items.Count,
                            tag,
                            tuple.Items.Count - 1,
                            new RequiredList()
                        ))))
                {
                    return false;
                }

                return HasOnlyLocalCalls(
                    parent,
                    3,
                    (source, edge) =>
                {
                    if (source.Name == parent.Name && source.Arity == parent.Arity)
                    {
                        return true;
                    }
                    if (source.Arity != 1 || source.IsInlineFailure || owner.IsDeclaredNative((source.Name, source.Arity))
                        || !TryEmitRecordFoldFinish(source, checkOnly: true)
                        || source.Clauses[0].Body is not Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Value: Expr.RecordConstruction record },
                            Expr.Match { Value: Expr.Call start }, ..
                        ]
                        } || !ReferenceEquals(start, edge) || !CreatesOwnedRecord(record, update))
                    {
                        return false;
                    }

                    var field = record.Definition.Fields[counter - 1];
                    var initial = record.Fields.FirstOrDefault(f => f.Name == field.Name)?.Value ?? field.Value;
                    if (initial is not Expr.Literal { Value: Integer integer }
                        || integer.Value < 0 || integer.Value > int.MaxValue)
                    {
                        return false;
                    }
                    seed = Math.Min(seed ?? long.MaxValue, (long)integer.Value);

                    return true;
                }
                );
            }
            ))
            {
                return null;
            }

            return seed;
        }

        private bool TryEmitOwnedCounterFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                var adjacent,
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable old
                        ]
                        } pair], Tail: Erlang.Pattern.Variable tail
                    },
                        Erlang.Pattern.Variable acc, Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable number, Value: Expr.RecordAccess { Value: Expr.Variable current } read },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable list, Value: Expr.List
                            {
                                Items: [Expr.Tuple { Items: [Expr.Variable original, Expr.Variable assigned] }],
                                Tail: Expr.RecordAccess { Value: Expr.Variable prior } stack
                            }
                        },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable input,
                            Expr.List
                            {
                                Items: [Expr.Tuple
                                {
                                    Items: [
                                Expr.Literal { Value: Atom rebuilt }, Expr.Variable label
                            ]
                                }], Tail: Expr.Variable previous
                            },
                            Expr.RecordUpdate
                            {
                                Value: Expr.Variable record, Fields: [
                                { Value: Expr.Variable payload } field,
                                {
                                    Value: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus,
                                        Left: Expr.Variable lhs, Right: Expr.Literal { Value: Integer amount }
                                    } increment
                                } counter
                            ]
                            } update
                        ]
                        } advance
                    ]
                    }
                } normal,
                var marker, var fallback, var empty
            ] || !DistinctBindings(
                old,
                tail,
                acc,
                state,
                number,
                list
            )
                || current.Name != state.Name || prior.Name != state.Name || record.Name != state.Name
                || original.Name != old.Name || assigned.Name != number.Name || input.Name != tail.Name
                || !rebuilt.Equals(tag) || label.Name != number.Name || previous.Name != acc.Name
                || payload.Name != list.Name || lhs.Name != number.Name || advance.Function != function.Name
                || read.Name != update.Name || read.Arity != update.Arity || counter.Index != read.Index
                || stack.Name != update.Name || stack.Arity != update.Arity || field.Index != stack.Index
                || field.Index <= 0 || counter.Index <= field.Index || counter.Index >= update.Arity
                || amount.Value < 1 || amount.Value > int.MaxValue || update.Arity >= RecordUpdateArityLimit
                || increment.SourceLine <= 0 || adjacent is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom matched }, Erlang.Pattern.Variable before
                        ]
                        } head], Tail: Erlang.Pattern.Variable rest
                    },
                        AliasPattern outer, AliasPattern owned
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.List
                            {
                                Items: [
                            Expr.Tuple { Items: [Expr.Variable source, Expr.Variable destination] }
                        ], Tail: Expr.Variable saved
                            }
                        },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable next, Expr.Variable same,
                            Expr.RecordUpdate { Value: Expr.Variable modify, Fields: [{ Value: Expr.Variable data } item] } merge
                        ]
                        } consume
                    ]
                    }
                }
                || !matched.Equals(tag) || !TryReadPatternAlias(outer, out var retained, out var inputShape)
                || inputShape is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom known }, Erlang.Pattern.Variable after
                ]
                    }], Tail: { } ignored
                } || !IsEffectWildcard(ignored)
                || !TryReadPatternAlias(owned, out var handle, out var stateShape)
                || stateShape is not Erlang.Pattern.Tuple recordShape || !HasTupleTag(recordShape, out var recordTag)
                || recordTag.Name != update.Name || recordShape.Items.Count != update.Arity
                || recordShape.Items[field.Index] is not Erlang.Pattern.Variable prefix
                || !HasOnlyRecordBindings(recordShape, field.Index)
                || !DistinctBindings(
                    before,
                    rest,
                    retained,
                    handle,
                    prefix,
                    after,
                    bound
                )
                || source.Name != before.Name || destination.Name != after.Name || saved.Name != prefix.Name
                || next.Name != rest.Name || same.Name != retained.Name || modify.Name != handle.Name
                || item.Index != field.Index || data.Name != bound.Name || merge.Arity != update.Arity
                || merge.Name != update.Name || consume.Function != function.Name)
            {
                return false;
            }

            if (marker is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable remains },
                        Erlang.Pattern.Variable keep, Erlang.Pattern.Variable sourceRecord
                    ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable end,
                        Expr.List { Items: [Expr.Variable currentItem], Tail: Expr.Variable output },
                        Expr.RecordUpdate
                        {
                            Value: Expr.Variable originalRecord, Fields: [
                            { Value: Expr.RecordAccess { Value: Expr.Variable selected } access } index
                        ]
                        } copy
                    ]
                    } capture
                } || !TryReadPatternAlias(alias, out var full, out var shape)
                || shape is not Erlang.Pattern.Tuple tuple || !HasTupleTag(tuple, out var kind)
                || tuple.Items.Count <= pair.Items.Count || !tuple.Items.Skip(1).All(IsEffectWildcard)
                || !DistinctBindings(
                    remains,
                    keep,
                    sourceRecord,
                    full
                ) || remains.Name != end.Name
                || currentItem.Name != full.Name || output.Name != keep.Name || originalRecord.Name != sourceRecord.Name
                || selected.Name != sourceRecord.Name || access.Index != counter.Index
                || access.Arity != update.Arity || access.Name != update.Name || copy.Name != update.Name
                || copy.Arity != update.Arity || index.Index <= 0 || index.Index >= update.Arity
                || index.Index == field.Index || index.Index == counter.Index || capture.Function != function.Name
                || fallback is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable any], Tail: Erlang.Pattern.Variable remaining },
                        Erlang.Pattern.Variable priorRows, Erlang.Pattern.Variable unchanged
                    ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable remainder, Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable rows },
                        Expr.Variable passed
                    ]
                    } collect
                } || !DistinctBindings(
                    any,
                    remaining,
                    priorRows,
                    unchanged
                ) || remaining.Name != remainder.Name
                || any.Name != value.Name || priorRows.Name != rows.Name || unchanged.Name != passed.Name
                || collect.Function != function.Name || empty is not
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable final, Erlang.Pattern.Variable result],
                    Body: Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second] }
                } || !IsEmptyListPattern(nil) || !DistinctBindings(final, result)
                || final.Name != first.Name || result.Name != second.Name
                || ReadCounterSeed(function, update, counter.Index) is not long minimum)
            {
                return false;
            }

            return EmitRewriteWidths(
                [new(adjacent, head, tag), new(normal, pair, tag), new(marker, tuple, kind)],
                3,
                ReadWidth,
                () =>
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 4);
                    PrependAndLoop(collect);
                },
                proper: true,
                complete: () =>
                {
                    EmitOwnedRecordHeap(3, 3);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 2);
                }
            );

            void PrependAndLoop(Expr.Call again)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 1);
                EmitRegisterTailTarget(again, 3);
            }

            void Update(params (int Slot, int Register, long? Minimum)[] writes)
            {
                owner.Op(UpdateRecord, AtomTag, owner.Intern(UniqueRecordUpdateHint));
                owner.Operand(BeamWire.UnsignedTag, update.Arity);
                owner.EmitTypedRegister(2, TupleTypeBits);
                owner.Operand(XRegisterTag, 2);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2 * writes.Length);
                foreach (var write in writes)
                {
                    owner.Operand(BeamWire.UnsignedTag, write.Slot + 1);
                    owner.EmitTypedRegister(write.Register,
                        write.Minimum.HasValue ? IntegerTypeBits : ConsTypeBits, lower: write.Minimum);
                }
            }

            void Pair(int key, int history)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 3);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, key);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), history, 3);
            }

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] group)
            {
                int recordWords = update.Arity + 1;
                if (group.Length == 1)
                {
                    return () =>
                    {
                        owner.EmitTuplePart(3, 0, 4);
                        owner.EmitAtomTest(4, kind.Name, labels.Failure);
                        EmitOwnedRecordHeap(recordWords + ConsHeapWords, 4);
                        owner.EmitTuplePart(2, counter.Index, 4);
                        Update((index.Index, 4, minimum));
                        PrependAndLoop(capture);
                    };
                }
                int allocate = labels.Reserve();

                return () =>
                {
                    owner.EmitTuplePart(3, 0, 4);
                    owner.EmitAtomTest(4, tag.Name, labels.Failure);
                    owner.EmitTuplePart(3, 1, 3);
                    owner.EmitNonemptyList(1, allocate);
                    owner.Op(GetHead, XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 4);
                    owner.EmitRecordTest(
                        allocate,
                        XRegisterTag,
                        4,
                        known,
                        2
                    );
                    EmitOwnedRecordHeap(recordWords + 3 + ConsHeapWords, 5);
                    owner.EmitTuplePart(2, field.Index, 5);
                    owner.EmitTuplePart(4, 1, 4);
                    Pair(4, 5);
                    Update((field.Index, 3, null));
                    EmitRegisterTailTarget(consume, 3);
                    Mark(allocate);
                    EmitOwnedRecordHeap(3 + ConsHeapWords, 4);
                    owner.EmitTuplePart(2, field.Index, 4);
                    owner.EmitTuplePart(2, counter.Index, 5);
                    Pair(5, 4);
                    owner.EmitLine(new BeamSourceLocation(location.File, increment.SourceLine));
                    owner.Op(GcBifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 6);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
                    owner.EmitTypedRegister(5, IntegerTypeBits, lower: minimum);
                    owner.LiteralOperand(amount);
                    owner.Operand(XRegisterTag, 4);
                    EmitOwnedRecordHeap(recordWords + 3 + ConsHeapWords, 6);
                    Update((field.Index, 3, null), (counter.Index, 4, minimum + (long)amount.Value));
                    owner.EmitTupleHeader(XRegisterTag, 2, 3);
                    owner.LiteralOperand(rebuilt);
                    owner.Operand(XRegisterTag, 5);
                    PrependAndLoop(advance);
                };
            }
        }
    }
}
