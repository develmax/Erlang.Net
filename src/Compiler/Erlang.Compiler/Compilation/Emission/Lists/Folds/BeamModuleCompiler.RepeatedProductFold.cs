using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RepeatedProductRow(
            int Field,
            Atom Empty,
            ValueLayer[] Product,
            Expr.Call Next
        );

        private sealed record ProductConflict(
            Expr.Call Error,
            Term Context,
            Term Reason,
            int? Field
        );

        private bool TryEmitRepeatedProductFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 5
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var nil, var finalPattern],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable completed,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable current, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                        Erlang.Pattern.Literal { Value: Atom selected }, Erlang.Pattern.Variable old
                                    ]
                                    }],
                                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapped }, Expr.Call reverse] }
                                },
                                { Guard: null, Patterns: [var ignored], Body: Expr.Variable same }
                            ]
                            }
                        },
                        Expr.RecordUpdate
                        {
                            Name: var name, Arity: var width, Value: Expr.Variable original,
                            Fields: [{ Value: Expr.Variable result } finish]
                        }
                    ]
                    }
                }
                || !IsEmptyListPattern(nil) || !IsWildcard(ignored) || !IsListReverse(reverse)
                || !MatchesVariables(reverse.Arguments, old) || !selected.Equals(wrapped)
                || ReadSelectedRecordAlias(finalPattern, name, width) is not { Item: Erlang.Pattern.Variable active } end
                || !DistinctBindings(
                    end.State,
                    active,
                    completed,
                    old
                ) || end.Field != finish.Index
                || current.Name != active.Name || same.Name != active.Name || result.Name != completed.Name || original.Name != end.State.Name)
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, RepeatedProductRow>(AtomDispatchOrder);
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (var row in function.Clauses.Skip(1).SkipLast(2))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value] }],
                            Tail: Erlang.Pattern.Variable tail
                        }, Erlang.Pattern.Variable state],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.RecordConstruction { Wildcard: null } build },
                            Expr.Call next
                        ]
                        }
                    }
                    || !DistinctBindings(
                        state,
                        value,
                        tail,
                        updated
                    ) || !Self(next, tail, updated)
                    || build.Definition.Name != name || ReadFoldGuard(row.Guard) is not { } guard
                    || !IsFoldField(
                        guard.Access,
                        state.Name,
                        name,
                        width
                    ) || guard.Access.Index <= 0 || guard.Access.Index >= width
                    || ReadValueLayers(build, value) is not { Length: > 0 } layers
                    || layers[^1].Tuple is not { } product || product.Length != width || product[guard.Access.Index] is not null
                    || !rows.TryAdd(key, new RepeatedProductRow(
                        guard.Access.Index,
                        guard.Empty,
                        layers,
                        next
                    )))
                {
                    return false;
                }

                edges.Add(next);
            }

            if (function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom repeated }, Erlang.Pattern.Variable item] }],
                        Tail: Erlang.Pattern.Variable remaining
                    }, var aggregate],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable stack,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable tested, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                        Erlang.Pattern.Literal { Value: Atom keyName }, Erlang.Pattern.Variable values
                                    ]
                                    }],
                                    Body: Expr.Tuple
                                    {
                                        Items: [
                                        Expr.Literal { Value: Atom outputTag },
                                        Expr.List { Items: [Expr.Variable incoming], Tail: Expr.Variable retained }
                                    ]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [var other],
                                    Body: Expr.Call
                                    {
                                        Arguments: [var context, Expr.Tuple
                                        {
                                            Items: [
                                        Expr.Literal reason, Expr.Variable duplicate, Expr.Variable existing
                                    ]
                                        }]
                                    } reject
                                }
                            ]
                            }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable changed, Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable before, Fields: [{ Value: Expr.Variable replacement } update]
                            } set
                        },
                        Expr.Call recurse
                    ]
                    }
                }
                || !rows.TryGetValue(repeated, out var repeatedRow) || repeatedRow.Field != end.Field
                || ReadSelectedRecordAlias(aggregate, name, width) is not { Item: Erlang.Pattern.Variable prior } alias
                || alias.Field != end.Field || set.Name != name || set.Arity != width || update.Index != end.Field
                || !DistinctBindings(
                    item,
                    remaining,
                    alias.State,
                    prior,
                    values,
                    stack,
                    changed
                )
                || !IsWildcard(other) || !selected.Equals(keyName) || !selected.Equals(outputTag)
                || prior.Name != tested.Name || prior.Name != existing.Name || incoming.Name != item.Name || retained.Name != values.Name
                || duplicate.Name != item.Name || !HasOrdinaryClosedTryTarget(reject) || !NeverReturns(reject, [])
                || !TryFoldSourceConstant(context, out var position)
                || before.Name != alias.State.Name || replacement.Name != stack.Name || !Self(recurse, remaining, changed))
            {
                return false;
            }

            // Projected writes replace the entire record. The accumulating
            // column either resets to its sentinel or receives a tuple.
            edges.Add(recurse);
            foreach (var row in rows.Values)
            {
                if (row.Field == end.Field
                    ? row.Product.Length < 2 || row.Product[^2].Tuple is null
                    : !repeatedRow.Empty.Equals(row.Product[^1].Tuple![end.Field]))
                {
                    return false;
                }
            }

            if (!HasFreshFoldEntries(
                function,
                1,
                name,
                width,
                edges,
                record =>
                    TryFoldSourceConstant(RecordExpressions.Create(record).Items[end.Field], out var initial)
                    && repeatedRow.Empty.Equals(initial)
            )
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable kind, Erlang.Pattern.Variable payload] }],
                        Tail: var discarded
                    }, Erlang.Pattern.Variable saved],
                    Body: Expr.Case { Value: Expr.Variable selector } errors
                }
                || discarded is null || !IsWildcard(discarded) || !DistinctBindings(kind, payload, saved)
                || kind.Name != selector.Name || errors.Clauses.Count != rows.Count + 1)
            {
                return false;
            }

            var conflicts = new SortedDictionary<Atom, ProductConflict>(AtomDispatchOrder);
            ProductConflict? unknown = null;
            foreach (var error in errors.Clauses)
            {
                if (error is not
                    {
                        Guard: null, Patterns: [var pattern],
                        Body: Expr.Call { Arguments: [var site, Expr.Tuple { Items: [Expr.Literal detail, Expr.Variable arg, var data] }] } raise
                    } || !HasOrdinaryClosedTryTarget(raise) || !TryFoldSourceConstant(site, out var info))
                {
                    return false;
                }

                if (pattern is Erlang.Pattern.Literal { Value: Atom atom } && rows.ContainsKey(atom) && payload.Name == arg.Name
                    && data is Expr.RecordAccess read && IsFoldField(
                        read,
                        saved.Name,
                        name,
                        width
                    )
                    && conflicts.TryAdd(atom, new ProductConflict(
                        raise,
                        info,
                        detail.Value,
                        read.Index
                    )))
                {
                    continue;
                }

                if (!ReferenceEquals(error, errors.Clauses[^1]) || !IsWildcard(pattern)
                    || arg.Name != kind.Name || data is not Expr.Variable raw || raw.Name != payload.Name)
                {
                    return false;
                }

                unknown = new ProductConflict(
                    raise,
                    info,
                    detail.Value,
                    null
                );
            }

            if (unknown is null || conflicts.Count != rows.Count)
            {
                return false;
            }

            int mixed = AtomTypeBits | TupleTypeBits;
            int conflict = Label();
            int endOfList = Label();
            EmitProjectList(
                0,
                2,
                3,
                endOfList
            );
            owner.EmitTupleCheck(2, 2, failure);
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitTuplePart(2, 1, 2);
            var branches = rows.Reverse().Select(row => (row.Key, row.Value, Label: Label())).ToArray();
            EmitLiteralBranches(0, conflict, branches.Select(row => ((Term)row.Key, row.Label)).ToArray());
            foreach (var (key, row, entry) in branches)
            {
                Mark(entry);
                bool extend = key.Equals(repeated);
                int previous = extend ? 0 : 4;
                int hasValue = extend ? Label() : conflict;
                owner.EmitTuplePart(1, row.Field, previous);
                owner.Op(ExactEqualTest, LabelTag, hasValue);
                if (row.Field == end.Field)
                {
                    owner.EmitTypedRegister(previous, mixed);
                }
                else
                {
                    owner.Operand(XRegisterTag, previous);
                }

                owner.LiteralOperand(row.Empty);
                EmitOwnedRecordHeap(row.Product.Sum(layer => layer.Words), 4);
                EmitValueLayers(row.Product, 2, 1);
                owner.MoveToX0(XRegisterTag, 3);
                EmitPreparedTail(row.Next, location);
                if (!extend)
                {
                    continue;
                }

                Mark(hasValue);
                int wrongTag = Label();
                EmitDetailRecordTest(
                    0,
                    2,
                    selected,
                    wrongTag,
                    TupleTypeBits
                );
                EmitOwnedRecordHeap(width + 1 + ConsHeapWords + 3, 4);
                owner.EmitTuplePart(0, 1, 0);
                EmitFormatCons(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0,
                    0
                );
                EmitMatchedPair(selected, 0);
                EmitFoldRecordSet(
                    width,
                    1,
                    1,
                    end.Field,
                    () => owner.EmitTypedRegister(0, TupleTypeBits)
                );
                owner.MoveToX0(XRegisterTag, 3);
                EmitPreparedTail(recurse, location);
                Mark(wrongTag);
                Reject(new ProductConflict(
                    reject,
                    position,
                    reason.Value,
                    null
                ), false);
            }

            Mark(conflict);
            int unknownKey = Label();
            var details = conflicts.Reverse().Select(row => (row.Key, row.Value, Label: Label())).ToArray();
            EmitLiteralBranches(0, unknownKey, details.Select(row => ((Term)row.Key, row.Label)).ToArray());
            foreach (var (_, detail, entry) in details)
            {
                Mark(entry);
                Reject(detail, false);
            }

            Mark(unknownKey);
            Reject(unknown, true);
            Mark(endOfList);
            EmitProjectionTest(IsNil, 0, failure);
            int unchanged = Label();
            int join = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.Op(GetTupleElement, XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, end.Field);
            owner.Operand(YRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, unchanged);
            owner.EmitTypedRegister(0, mixed, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(selected);
            EmitSavedTuplePart(
                0,
                1,
                XRegisterTag,
                0
            );
            owner.InitStackSlot(0);
            EmitBranchCall(reverse, location);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(selected, 0);
            owner.Op(Jump, LabelTag, join);
            Mark(unchanged);
            ReloadOutgoingY(0, 0);
            Mark(join);
            EmitOwnedRecordHeap(width + 1, 1);
            EmitFoldRecordSet(
                width,
                1,
                0,
                end.Field,
                () => owner.EmitTypedRegister(0, mixed),
                inputTag: YRegisterTag
            );
            owner.EmitFrameReturn(2);

            return true;

            bool Self(Expr.Call call, Erlang.Pattern.Variable tail, Erlang.Pattern.Variable state) =>
                call.Function == function.Name && MatchesVariables(call.Arguments, tail, state) && HasOrdinaryClosedTryTarget(call);

            void Reject(ProductConflict detail, bool raw)
            {
                EmitOwnedRecordHeap(4, 3);
                if (detail.Field is int field)
                {
                    owner.EmitTuplePart(1, field, 0);
                }

                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(detail.Reason);
                owner.Operand(XRegisterTag, raw ? 0 : 2);
                owner.Operand(XRegisterTag, raw ? 2 : 0);
                owner.EmitConstant(detail.Context, 0);
                EmitPreparedTail(detail.Error, location);
            }
        }
    }
}
