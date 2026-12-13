using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCollectedLookups(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Arity == 2 && ReadSplitLookup(function) is { } split)
            {
                EmitSplitLookup(split);

                return true;
            }

            return function.Arity == 3 && (TryEmitCompositeLookup(function, failure)
                || TryEmitNestedRecovery(function)
                || TryEmitLookupWalk(function, failure)
                || TryEmitCollectedReset(function, failure))
                || function.Arity == 4 && TryEmitPositiveKeyForward(function, failure)
                || function.Arity == 2 && TryEmitMemberAccumulator(function, failure)
                || function.Arity == 1 && TryEmitAppendedLookup(function);
        }

        private sealed record SplitLookup(
            Expr.Case Choice,
            Expr.Call Lookup,
            Expr.Call? Update,
            Term? Replacement,
            Atom Single,
            (Atom Outer, Atom Inner) Missing,
            Expr.Call Match,
            Term Inner,
            Term Outer,
            Expr.Call Map,
            Expr.Call? Visit,
            Atom Collection,
            (Atom Outer, Atom Inner) Unexpected
        );

        private SplitLookup? ReadSplitLookup(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable table, Erlang.Pattern.Variable key], Guard: var atom,
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call lookup },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Tail: null, Items: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable actual]
                                }]
                            }], Body: var found
                        },
                        { Guard: null, Patterns: [var nil], Body: var absent }]
                    } choice
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable all, Erlang.Pattern.Variable group],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [Expr.Variable source, Expr.Tuple
                                {
                                    Items: [Expr.Tuple { Items: [Expr.Variable selector, Expr.Literal inner] }, Expr.Literal outer]
                                }]
                            } match
                        },
                        Clauses: [
                        { Patterns: [Erlang.Pattern.Variable rows], Guard: var list, Body: var transform },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var bad }]
                    }
                }]
                || !DistinctBindings(table, key, actual) || !IsUnaryEntryTest(atom, AutoImportNames.IsAtom, key)
                || !MatchesVariables(lookup.Arguments, table, key) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || same.Name != key.Name || ReadClosedListPattern(nil) is not Nil
                || ReadNestedTagResult(absent, key) is not { } missing
                || !DistinctBindings(all, group, rows) || !DistinctBindings(all, group, other)
                || all.Name != source.Name || group.Name != selector.Name || !TryResolveOrdinaryCallTarget(match, out _)
                || !IsUnaryEntryTest(list, AutoImportNames.IsList, rows) || ReadNestedTagResult(bad, other) is not { } unexpected)
            {
                return null;
            }

            Expr.Call? update = null;
            Term? replacement = null;
            if (found is Expr.Sequence
                {
                    Items: [Expr.Call
                    {
                        Arguments: [Expr.Variable ownerName, Expr.Tuple { Items: [Expr.Variable old, Expr.Literal value] }]
                    } write, var response]
                }
                && ownerName.Name == table.Name && old.Name == key.Name && TryResolveOrdinaryCallTarget(write, out _))
            {
                update = write;
                replacement = value.Value;
                found = response;
            }

            if (found is not Expr.Tuple { Items: [Expr.Literal { Value: Atom single }, Expr.Variable saved] }
                || saved.Name != actual.Name)
            {
                return null;
            }

            Expr.Call? visit = null;
            Expr.Call map;
            Atom collection;
            if (transform is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call build },
                        Expr.Call action,
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom status }, Expr.Variable returned] }]
                }
                && DistinctBindings(
                    all,
                    group,
                    rows,
                    bound
                ) && returned.Name == bound.Name
                && MatchesVariables(
                    action.Arguments,
                    all,
                    group,
                    bound
                ) && TryResolveOrdinaryCallTarget(action, out _))
            {
                map = build;
                visit = action;
                collection = status;
            }
            else if (transform is Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Call mapped] })
            {
                map = mapped;
                collection = result;
            }
            else
            {
                return null;
            }

            if (!MatchesVariables(map.Arguments, rows) || !TryResolveOrdinaryCallTarget(map, out _))
            {
                return null;
            }

            return new(
                choice,
                lookup,
                update,
                replacement,
                single,
                missing,
                match,
                inner.Value,
                outer.Value,
                map,
                visit,
                collection,
                unexpected
            );
        }

        private void EmitLookupMatch(int keyType, int failure, int? save)
        {
            int tail = keyType == AtomTypeBits ? 2 : 0;
            int key = save.HasValue ? 1 : tail;
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                tail
            );
            owner.EmitTupleCheck(1, 2, failure);
            if (save is int slot)
            {
                SaveRequestField(1, 1, slot);
            }

            EmitProjectionTest(IsNil, tail, failure);
            owner.EmitTuplePart(1, 0, key);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, key);
            owner.EmitTypedRegister(0, keyType, registerTag: YRegisterTag);
        }

        private void EmitLookupValue(Atom tag, int slots, bool saved)
        {
            EmitOwnedRecordHeap(3, saved ? 0 : 2);
            if (!saved)
            {
                owner.EmitTuplePart(1, 1, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(tag);
            owner.Operand(saved ? YRegisterTag : XRegisterTag, 0);
            owner.EmitFrameReturn(slots);
        }

        private void EmitLookupMissing((Atom Outer, Atom Inner) error, int slot, int slots)
        {
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(error.Inner);
            owner.Operand(YRegisterTag, slot);
            EmitWrappingPair(error.Outer, 0);
            owner.EmitFrameReturn(slots);
        }

        private void EmitSplitLookup(SplitLookup plan)
        {
            int single = Label();
            int absent = Label();
            int grouped = Label();
            int collection = Label();
            int other = Label();
            int failure = Label();
            int slot = plan.Update is null ? 1 : 2;
            EmitProjectionTest(IsAtom, 1, grouped);
            EmitFrameAllocation(2, slot + 1);
            SaveOutgoingX(1, 0);
            if (plan.Update is not null)
            {
                SaveOutgoingX(0, 1);
            }

            owner.Op(CatchEnter, YRegisterTag, slot);
            owner.Operand(LabelTag, single);
            var at = EmitBranchCall(plan.Lookup, location);
            Mark(single);
            owner.Op(CatchEnd, YRegisterTag, slot);
            EmitProjectionTest(IsNonemptyList, 0, absent);
            EmitLookupMatch(AtomTypeBits, failure, plan.Update is null ? null : slot);
            if (plan.Update is null)
            {
                EmitLookupValue(plan.Single, slot + 1, false);
            }
            else
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(plan.Replacement!);
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(slot, 1);
                EmitBranchCall(plan.Update, at);
                EmitLookupValue(plan.Single, 1, true);
            }

            Mark(absent);
            EmitProjectionTest(IsNil, 0, failure);
            EmitLookupMissing(plan.Missing, 0, slot + 1);

            Mark(grouped);
            slot = plan.Visit is null ? 0 : 2;
            EmitFrameAllocation(2, slot + 1, 6);
            if (slot != 0)
            {
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
            }

            int temporary = slot == 0 ? 1 : 0;
            owner.EmitTupleHeader(XRegisterTag, 2, temporary);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Inner);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, temporary);
            owner.LiteralOperand(plan.Outer);
            owner.Op(CatchEnter, YRegisterTag, slot);
            owner.Operand(LabelTag, collection);
            if (slot != 0)
            {
                ReloadOutgoingY(1, 0);
            }

            at = EmitBranchCall(plan.Match, location);
            Mark(collection);
            owner.Op(CatchEnd, YRegisterTag, slot);
            EmitProjectionTest(IsList, 0, other);
            at = EmitBranchCall(plan.Map, at);
            if (plan.Visit is null)
            {
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(plan.Collection, 0);
                owner.EmitFrameReturn(1);
            }
            else
            {
                ReloadOutgoingY(1, 2);
                SaveOutgoingX(0, slot);
                ReloadOutgoingY(0, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                EmitRangeTrim(slot, 1);
                EmitBranchCall(plan.Visit, at);
                EmitLookupValue(plan.Collection, 1, true);
            }

            Mark(other);
            EmitNestedTagResult(plan.Unexpected, 0, slot + 1);
            EmitBooleanCaseFailure(failure, CaseSourceLocation(plan.Choice));
        }

        private bool TryEmitCompositeLookup(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: var atom, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable group, Erlang.Pattern.Variable id],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Tuple pair },
                            Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call lookup },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List
                                {
                                    Tail: null, Items: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Variable matched, Erlang.Pattern.Variable value]
                                    }]
                                }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom ok }, Expr.Variable actual] }
                            },
                            { Guard: null, Patterns: [var ignored], Body: var fallback }]
                        }]
                    }
                }]
                || !IsUnaryEntryTest(atom, AutoImportNames.IsAtom, id) || !DistinctBindings(
                    context,
                    group,
                    id,
                    key,
                    value
                )
                || !MatchesVariables(pair.Items, group, id) || !MatchesVariables(lookup.Arguments, context, key)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || key.Name != matched.Name || value.Name != actual.Name
                || !IsWildcard(ignored) || ReadNestedTagResult(fallback, id) is not { } error)
            {
                return false;
            }

            int caught = Label();
            int missing = Label();
            EmitProjectionTest(IsAtom, 2, failure);
            EmitFrameAllocation(3, 3, 3);
            SaveOutgoingX(2, 1);
            owner.EmitTupleHeader(YRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(CatchEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, caught);
            ReloadOutgoingY(0, 1);
            EmitBranchCall(lookup, location);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 2);
            EmitProjectionTest(IsNonemptyList, 0, missing);
            EmitLookupMatch(TupleTypeBits, missing, null);
            EmitLookupValue(ok, 3, false);
            Mark(missing);
            EmitLookupMissing(error, 1, 3);

            return true;
        }

        private bool TryEmitNestedRecovery(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable key, Erlang.Pattern.Variable amount],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call operation },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom exit }, Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom reason }, Erlang.Pattern.Variable ignored]
                                }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Call { Arguments: [Expr.Variable receiver, Expr.Tuple pair] } recover, Expr.Variable output]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Variable result }]
                    }
                }]
                || !DistinctBindings(
                    context,
                    key,
                    amount,
                    value
                )
                || !IsWildcard(ignored) && !DistinctBindings(
                    context,
                    key,
                    amount,
                    ignored
                )
                || !MatchesVariables(
                    operation.Arguments,
                    context,
                    key,
                    amount
                ) || !TryResolveOrdinaryCallTarget(operation, out _)
                || receiver.Name != context.Name || !MatchesVariables(pair.Items, key, amount)
                || !TryResolveOrdinaryCallTarget(recover, out _) || output.Name != amount.Name || result.Name != value.Name)
            {
                return false;
            }

            int caught = Label();
            int done = Label();
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.Op(CatchEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, caught);
            var at = EmitBranchCall(operation, location);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 3);
            EmitDetailRecordTest(
                0,
                2,
                exit,
                done
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitDetailRecordTest(
                1,
                2,
                reason,
                done
            );
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(recover, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.EmitFrameReturn(4);

            return true;
        }

        private bool TryEmitPositiveKeyForward(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable group, Erlang.Pattern.Variable id,
                        Erlang.Pattern.Variable increment],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var atom,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: var integer,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Greater, Left: Expr.Variable input, Right: Expr.Literal { Value: Integer limit }
                            }
                        }
                    },
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Tuple pair }, Expr.Call call]
                    }
                }]
                || !DistinctBindings(
                    context,
                    group,
                    id,
                    increment,
                    key
                )
                || !IsUnaryEntryTest(atom, AutoImportNames.IsAtom, id) || !IsUnaryEntryTest(integer, AutoImportNames.IsInteger, increment)
                || input.Name != increment.Name || !MatchesVariables(pair.Items, group, id)
                || !MatchesVariables(
                    call.Arguments,
                    context,
                    key,
                    increment
                ) || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            EmitProjectionTest(IsAtom, 2, failure);
            EmitProjectionTest(IsInteger, 3, failure);
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.EmitTypedRegister(3, IntegerTypeBits);
            owner.LiteralOperand(new Integer(limit.Value + 1));
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            EmitPreparedTail(call, location);

            return true;
        }

        // Only removing elements or consing onto the same accumulator preserves
        // a proper-list seed. The tested predicate must itself return a boolean.
        internal static bool IsMemberAccumulator(FunctionDefinition function)
        {
            return function.Clauses is [
            {
                Guard: null, Patterns: [var nil, Erlang.Pattern.Variable result], Body: Expr.Variable returned
            },
            {
                Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable acc],
                Body: Expr.Case { Value: Expr.Call { Module: "lists", Function: "member", DynamicRemote: false } test } choice
            }]
                && ReadClosedListPattern(nil) is Nil && !IsWildcard(result) && returned.Name == result.Name
                && DistinctBindings(head, tail, acc) && MatchesVariables(test.Arguments, head, tail)
                && ReadBooleanBranches(choice, out var positive, out var negative)
                && positive is Expr.Call { Module: null, DynamicRemote: false } skip
                && negative is Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable rest, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable previous }]
                } keep
                && skip.Function == function.Name && keep.Function == function.Name && MatchesVariables(skip.Arguments, tail, acc)
                && rest.Name == tail.Name && item.Name == head.Name && previous.Name == acc.Name;
        }

        private bool TryEmitMemberAccumulator(FunctionDefinition function, int failure)
        {
            if (!IsMemberAccumulator(function) || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            var choice = (Expr.Case)function.Clauses[1].Body;
            var test = (Expr.Call)choice.Value;
            int add = Label();
            int empty = Label();
            EmitProjectionTest(IsNonemptyList, 0, empty);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(test, location);
            EmitConfigurationAtomTest(Term.A(ErlangBooleanAtoms.True), add);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, entry), 2, 3);
            Mark(add);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.instructions.WriteByte(PutList);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, entry), 2, 3);
            Mark(empty);
            EmitProjectionTest(IsNil, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitAppendedLookup(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable table],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable prefix, Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Literal which] } lookup,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.List
                                    {
                                        Tail: null, Items: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable field]
                                        }]
                                    }], Body: Expr.Variable selected
                                },
                                { Guard: null, Patterns: [var nil], Body: var fallback }]
                            } choice
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable rows,
                            Value: Expr.Call { Arguments: [Expr.Variable target, var pattern] } query
                        },
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable captured, Right: Expr.Call
                            {
                                Arguments: [Expr.Call
                                {
                                    Arguments: [Expr.Call { Arguments: [Expr.Variable records, var seed] } collect]
                                } map]
                            } sort
                        } append]
                    }
                }]
                || !DistinctBindings(table, prefix, rows) || !DistinctBindings(table, field)
                || input.Name != table.Name || target.Name != table.Name || field.Name != selected.Name
                || ReadClosedListPattern(nil) is not Nil || !IsNilExpression(fallback) || !TryFoldSourceConstant(pattern, out var request)
                || records.Name != rows.Name || captured.Name != prefix.Name || !IsNilExpression(seed)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(query, out _)
                || !TryResolveOrdinaryCallTarget(collect, out _) || !TryResolveOrdinaryCallTarget(map, out _)
                || !TryResolveOrdinaryCallTarget(sort, out _))
            {
                return false;
            }

            int empty = Label();
            int join = Label();
            int bad = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(which.Value, 1);
            var at = EmitBranchCall(lookup, location);
            EmitProjectList(
                0,
                1,
                2,
                empty
            );
            EmitDetailRecordTest(
                1,
                2,
                key,
                bad
            );
            // The projected field is the value of the success arm at the frame join.
            owner.frameEntryTupleReads.Add((entries[(function.Name, function.Arity)], 1, 1, 1));
            owner.EmitTuplePart(1, 1, 1);
            EmitProjectionTest(IsNil, 2, bad);
            SaveOutgoingX(1, 0);
            JumpTo(join);
            Mark(empty);
            EmitProjectionTest(IsNil, 0, bad);
            owner.Op(Move, AtomTag, NilAtomIndex);
            owner.Operand(YRegisterTag, 0);
            Mark(join);
            owner.EmitConstant(request, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(query, at);
            owner.EmitConstant(Nil.Value, 1);
            at = EmitBranchCall(collect, at);
            at = EmitBranchCall(map, at);
            at = EmitBranchCall(sort, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppendTail(1);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitLookupWalk(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unused, var nil, Erlang.Pattern.Variable result],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom done }, Expr.Call final] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable remaining },
                        Erlang.Pattern.Variable acc],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable value]
                            }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable table, Expr.Variable next,
                                        Expr.List { Items: [Expr.Tuple item], Tail: Expr.Variable tail }]
                            } recur
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Variable reason]
                            }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Tuple { Items: [Expr.Literal status, Expr.Variable error] }]
                            } raise
                        }]
                    }
                }]
                || ReadClosedListPattern(nil) is not Nil || !DistinctBindings(unused, result)
                || !MatchesVariables(final.Arguments, result) || !TryResolveOrdinaryCallTarget(final, out _)
                || !DistinctBindings(
                    context,
                    key,
                    remaining,
                    acc,
                    value
                ) || !DistinctBindings(
                    context,
                    key,
                    remaining,
                    acc,
                    reason
                )
                || !MatchesVariables(lookup.Arguments, context, key) || !entries.ContainsKey((lookup.Function, 2))
                || !localFunctions.TryGetValue((lookup.Function, 2), out var definition) || owner.IsDeclaredNative((lookup.Function, 2))
                || ReadSplitLookup(definition) is not { } plan || accepted.Equals(rejected)
                || !plan.Single.Equals(accepted) || !plan.Collection.Equals(accepted)
                || !plan.Missing.Outer.Equals(rejected) || !plan.Unexpected.Outer.Equals(rejected)
                || table.Name != context.Name || next.Name != remaining.Name || !MatchesVariables(item.Items, key, value)
                || tail.Name != acc.Name || recur.Function != function.Name || !entries.TryGetValue((function.Name, 3), out int entry)
                || !status.Value.Equals(rejected) || error.Name != reason.Name
                || ReadStackFreeThrow(raise, requireCallerHandler: true) is not { } raised)
            {
                return false;
            }

            bool proper = HasOnlyLocalCalls(
                function,
                3,
                (caller, site) =>
                ReferenceEquals(site, recur)
                || caller.Clauses.Any(row => row.Body is Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable bound,
                        Value: Expr.Call { Module: null, DynamicRemote: false } collect
                    }, Expr.Catch { Operand: Expr.Call { Arguments: [_, Expr.Variable input, _] } iterate }]
                }
                && ReferenceEquals(iterate, site) && bound.Name == input.Name && !IsWildcard(bound)
                && localFunctions.TryGetValue((collect.Function, collect.Arguments.Count), out var producer)
                && !owner.IsDeclaredNative((producer.Name, producer.Arity)) && producer.Clauses is [
                { Body: Expr.Sequence { Items: [.., Expr.Binary { Operator: ErlangOperators.Append, Right: var sorted }] } }]
                && IsProperListGeneratorCall(sorted))
            );
            int rejectedCase = Label();
            int empty = Label();
            EmitProjectionTest(IsNonemptyList, 1, empty);
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.EmitListParts(
                1,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 1);
            var at = EmitBranchCall(lookup, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, accepted.Name, rejectedCase);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(PutList);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(3, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 4);
            Mark(rejectedCase);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitBranchTail(raised, 4, at);
            Mark(empty);
            if (!proper)
            {
                EmitProjectionTest(IsNil, 1, failure);
            }

            EmitFrameAllocation(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(final, location);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(done, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitCollectedReset(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [_, _, var nil], Body: var done } empty,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable table, Erlang.Pattern.Variable group, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, var unused] }],
                        Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Variable source, Expr.Tuple
                            {
                                Items: [Expr.Tuple pair, Expr.Literal replacement]
                            }]
                        } write, Expr.Call { Module: null, DynamicRemote: false } recur]
                    }
                }]
                || !HasUnconditionalParameters(empty with { Patterns = empty.Patterns.Take(2).ToArray() })
                || ReadClosedListPattern(nil) is not Nil || !TryFoldSourceConstant(done, out var result)
                || !DistinctBindings(
                    table,
                    group,
                    key,
                    tail
                ) || !IsWildcard(unused) || source.Name != table.Name
                || !MatchesVariables(pair.Items, group, key) || !TryResolveOrdinaryCallTarget(write, out _)
                || !MatchesVariables(
                    recur.Arguments,
                    table,
                    group,
                    tail
                ) || recur.Function != function.Name
                || !entries.TryGetValue((function.Name, 3), out var entry)
                || !HasOnlyLocalCalls(
                    function,
                    3,
                    (caller, site) =>
                    ReferenceEquals(site, recur) || ReadSplitLookup(caller) is { } split && ReferenceEquals(split.Visit, site)
                    && split.Map is { Module: null, DynamicRemote: false } map
                    && !owner.IsDeclaredNative((map.Function, 1)) && localFunctions.TryGetValue((map.Function, 1), out var mapper)
                    && mapper.IsRecursiveListMapper && mapper.RecursiveGenerator is
                    {
                        Items: [Expr.Tuple { Items.Count: 2 }],
                        Qualifiers: [ComprehensionQualifier.Generator { Strict: false }]
                    }
                ))
            {
                return false;
            }

            int finished = Label();
            EmitProjectionTest(IsNonemptyList, 2, finished);
            EmitFrameAllocation(3, 3, 6);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitListParts(
                2,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(replacement.Value);
            ReloadOutgoingY(2, 0);
            EmitBranchCall(write, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 3);
            Mark(finished);
            owner.EmitLiteralReturn(result);

            return true;
        }
    }
}
