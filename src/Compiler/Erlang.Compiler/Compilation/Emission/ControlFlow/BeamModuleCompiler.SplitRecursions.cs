using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSplitRecursions(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            return function.Arity switch
            {
                2 => TryEmitNoticeSeed(function) || TryEmitCheckedGeneratorMap(function, entry),
                3 => TryEmitRangeSplit(function, failure, entry) || TryEmitTagSplit(function, failure, entry) || TryEmitObservedCall(function),
                4 => TryEmitChangedSplit(function, failure, entry),
                _ => false
            };
        }

        private void EmitInputPairReturn(int live, int first, int? second)
        {
            EmitOwnedRecordHeap(3, live);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, first);
            if (second.HasValue)
            {
                owner.Operand(XRegisterTag, second.Value);
            }
            else
            {
                owner.LiteralOperand(Nil.Value);
            }

            owner.instructions.WriteByte(BeamEmissionFormat.Return);
        }

        private bool TryEmitRangeSplit(FunctionDefinition function, int failure, int entry)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable n, Erlang.Pattern.Variable list, Erlang.Pattern.Variable acc],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable tested,
                        Right: Expr.Literal { Value: Integer limit }
                    },
                    Body: Expr.Tuple { Items: [Expr.Variable saved, Expr.Variable original] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable count, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable result], Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Minus, Left: Expr.Variable input, Right: Expr.Literal
                            { Value: Integer amount }
                        } decrement, Expr.Variable remaining, Expr.List
                        { Items: [Expr.Variable value], Tail: Expr.Variable previous }]
                    } call
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable ignored, var nil, Erlang.Pattern.Variable none],
                    Body: Expr.Tuple { Items: [Expr.Variable final, var empty] }
                }]
                || !DistinctBindings(n, list, acc) || !DistinctBindings(
                    count,
                    head,
                    tail,
                    result
                )
                || n.Name != tested.Name || acc.Name != saved.Name || list.Name != original.Name
                || !limit.Value.IsZero || !amount.Value.IsOne || call.Function != function.Name || count.Name != input.Name
                || remaining.Name != tail.Name || head.Name != value.Name || previous.Name != result.Name
                || !IsEmptyListPattern(nil) || !IsNilExpression(empty) || IsWildcard(none)
                || ignored.Name == none.Name || final.Name != none.Name)
            {
                return false;
            }

            int advance = Label();
            int exhausted = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, advance);
            owner.LiteralOperand(limit);
            owner.Operand(XRegisterTag, 0);
            EmitInputPairReturn(3, 2, 1);
            Mark(advance);
            owner.EmitNonemptyList(1, exhausted);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = location;
            owner.EmitArithmeticLine(decrement.SourceLine, ref at);
            // A failed term-order test supplies a lower bound, not proof
            // of an integer. Keep the arithmetic badarith edge intact.
            EmitProjectionArithmetic(
                decrement,
                4,
                () => owner.EmitTypedRegister(0, AnyTypeBits, lower: 0),
                () => owner.LiteralOperand(amount)
            );
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, null);
            Mark(exhausted);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitInputPairReturn(3, 2, null);

            return true;
        }

        private bool TryEmitTagSplit(FunctionDefinition function, int failure, int entry)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable input } field,
                        Clauses: [_, _, ..,
                        {
                            Guard: null, Patterns: [var rest], Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable remaining, Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable left },
                                Expr.Variable right]
                            } fallback
                        }]
                    } choice
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(first, second) || x.Name != first.Name || y.Name != second.Name
                || !DistinctBindings(
                    head,
                    tail,
                    a,
                    b
                ) || input.Name != head.Name || !IsWildcard(rest)
                || remaining.Name != tail.Name || left.Name != a.Name || right.Name != b.Name || value.Name != head.Name
                || fallback.Function != function.Name)
            {
                return false;
            }

            var tags = new SortedSet<Atom>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var ignored] }],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable next, Expr.Variable keep,
                            Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable previous }]
                        } call
                    }
                    || !tags.Add(tag) || !IsWildcard(ignored) || call.Function != function.Name || next.Name != tail.Name
                    || keep.Name != a.Name || item.Name != head.Name || previous.Name != b.Name)
                {
                    return false;
                }
            }

            int match = Label();
            int other = Label();
            int nil = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                3,
                Term.A(field.Name),
                field.Arity
            );
            owner.EmitTuplePart(3, field.Index, 4);
            EmitTupleArityGuard(4, 2, other);
            owner.EmitTuplePart(4, 0, 4);
            EmitAtomMatrixSelection(4, other, tags.Select(tag => (tag, match)));
            Mark(match);
            Continue(2);
            Mark(other);
            Continue(1);
            Mark(nil);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitInputPairReturn(3, 1, 2);
            Mark(invalid);
            if (field.SourceLine > 0)
            {
                owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
            }

            owner.Op(BadRecord, XRegisterTag, 3);

            return true;

            void Continue(int index)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 4);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), index, index);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, null);
            }
        }

        private bool TryEmitNoticeSeed(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [var message, Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                    Expr.Variable a, Expr.Variable b, var x, var y]
                        } call]
                    }
                }]
                || !DistinctBindings(first, second) || a.Name != first.Name || b.Name != second.Name
                || !AttributeLiteral.TryNormalizeConstant(x, out Term left) || !AttributeLiteral.TryNormalizeConstant(y, out Term right)
                || !entries.TryGetValue((call.Function, 4), out int target) || ReadNoticeArguments(message) is not { } notice)
            {
                return false;
            }

            EmitBranchFrame(2, 0);
            owner.EmitDictionaryLookup(0, notice.Key);
            owner.EmitConstant(notice.Format, 3);
            owner.EmitConstant(notice.Subject, 2);
            owner.EmitConstant(Nil.Value, 4);
            owner.EmitConstant(notice.Level, 1);
            EmitBranchCall(notice.Call, location);
            owner.EmitConstant(left, 2);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(right, 3);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(call.Function, 4, target), 4, 2);

            return true;
        }

        private bool TryEmitChangedSplit(FunctionDefinition function, int failure, int entry)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable t },
                    Erlang.Pattern.Variable context, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.RecordAccess { Value: Expr.Variable source } field,
                        Expr.Variable key]
                        } test
                    } choice
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(first, second) || ignored.Name == first.Name || ignored.Name == second.Name
                || x.Name != first.Name || y.Name != second.Name || h.Name != source.Name || context.Name != key.Name
                || !TryResolveOrdinaryCallTarget(test, out _) || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable t1, Expr.Variable k1,
                    Expr.Variable keep1, Expr.List { Items: [Expr.Variable original], Tail: Expr.Variable end1 }]
                } positive
                || no is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable changed, Value: Expr.RecordUpdate
                        {
                            Value: Expr.Variable basis,
                            Fields: [{ Index: var index, Value: Expr.Literal value }]
                        } update
                    },
                    Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable t2, Expr.Variable k2,
                        Expr.List { Items: [Expr.Variable updated], Tail: Expr.Variable end2 }, Expr.Variable keep2]
                    } negative]
                }
                || !DistinctBindings(
                    h,
                    t,
                    context,
                    a,
                    b,
                    changed
                ) || update.Name != field.Name || update.Arity != field.Arity
                || index <= 0 || index >= field.Arity || field.Arity >= RecordUpdateArityLimit
                || positive.Function != function.Name || negative.Function != function.Name || basis.Name != h.Name
                || t1.Name != t.Name || t2.Name != t.Name || k1.Name != context.Name || k2.Name != context.Name
                || keep1.Name != a.Name || keep2.Name != b.Name || original.Name != h.Name || updated.Name != changed.Name
                || end1.Name != b.Name || end2.Name != a.Name)
            {
                return false;
            }

            int accepted = Label();
            int rejected = Label();
            int nil = Label();
            int unmatched = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                4,
                Term.A(field.Name),
                field.Arity
            );
            EmitFrameAllocation(5, 5);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            owner.EmitTuplePart(4, field.Index, 0);
            var previous = EmitBranchCall(test, location);
            EmitBooleanSelector(accepted, rejected, unmatched);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            ReloadOutgoingY(3, 2);
            Continue();
            Mark(rejected);
            EmitOwnedRecordHeap(field.Arity + 1 + ConsHeapWords, 0);
            EmitOwnedRecordUpdate(
                field.Arity,
                YRegisterTag,
                0,
                0,
                [(index, 0, 0, value.Value)]
            );
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(2, 3);
            Continue();
            Mark(nil);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitInputPairReturn(4, 2, 3);
            Mark(unmatched);
            EmitCaseEnd(CaseSourceLocation(choice) is { } at && at != previous ? at : null);
            Mark(invalid);
            if (field.SourceLine > 0 && field.SourceLine != previous.Line)
            {
                owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
            }

            owner.Op(BadRecord, XRegisterTag, 4);

            return true;

            void Continue()
            {
                ReloadOutgoingY(4, 1);
                ReloadOutgoingY(1, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 4, entry), 4, 5);
            }
        }

        private bool TryEmitObservedCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable m, Erlang.Pattern.Variable f, Erlang.Pattern.Variable a],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } read, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom plain }], Body: Expr.Call direct },
                        {
                            Guard: null, Patterns: [var other], Body: Expr.Sequence
                            {
                                Items: [var before,
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Catch { Operand: Expr.Call attempt } },
                        Expr.Case
                                {
                                    Value: Expr.Variable subject, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom caught },
                                Erlang.Pattern.Variable reason]
                                        }], Body: var failure
                                    },
                                    { Guard: null, Patterns: [var rest], Body: var success }]
                                },
                        Expr.Variable returned]
                            }
                        }]
                    }
                }]
                || !IsWildcard(other) || !IsWildcard(rest) || !DistinctBindings(
                    m,
                    f,
                    a,
                    result,
                    reason
                )
                || subject.Name != result.Name || returned.Name != result.Name || !owner.ResolvesErlangBif(read)
                || !IsForward(
                    direct,
                    m.Name,
                    f.Name,
                    a.Name
                ) || !IsForward(
                    attempt,
                    m.Name,
                    f.Name,
                    a.Name
                )
                || !TryResolveOrdinaryCallTarget(direct, out var external) || external is null
                || !TryResolveOrdinaryCallTarget(attempt, out _)
                || ReadNoticeArguments(
                    before,
                    m.Name,
                    f.Name,
                    a.Name
                ) is not { } entryNotice || !entryNotice.Key.Equals(key.Value)
                || ReadNoticeArguments(
                    failure,
                    m.Name,
                    f.Name,
                    a.Name,
                    reason.Name
                ) is not { } errorNotice
                || ReadNoticeArguments(success, result.Name) is not { } valueNotice)
            {
                return false;
            }

            int observed = Label();
            int handler = Label();
            int normal = Label();
            int join = Label();
            owner.EmitDictionaryLookup(3, key.Value);
            owner.EmitAtomTest(3, plain.Name, observed);
            EmitPreparedTail(direct, location);
            Mark(observed);
            EmitFrameAllocation(4, 4, 3 * ConsHeapWords);
            EmitFrameInitialization(3, 4);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            // No call occurs between the case selector and the first notice.
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 4);
            owner.EmitConstant(entryNotice.Level, 1);
            owner.EmitConstant(entryNotice.Subject, 2);
            owner.MoveToX0(XRegisterTag, 3);
            owner.EmitConstant(entryNotice.Format, 3);
            var previous = EmitBranchCall(entryNotice.Call, location);
            EnterCatch(3, handler);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(attempt, previous);
            EndCatch(3, handler);
            SaveOutgoingX(0, 3);
            owner.EmitRecordTest(
                normal,
                YRegisterTag,
                3,
                caught,
                2
            );
            EmitOwnedRecordHeap(4 * ConsHeapWords, 0);
            EmitSavedTuplePart(
                3,
                1,
                XRegisterTag,
                0
            );
            owner.EmitDictionaryLookup(1, errorNotice.Key);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int slot = 0; slot < 3; slot++)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, slot == 2 ? 4 : 0);
            }

            owner.EmitConstant(errorNotice.Subject, 2);
            owner.EmitConstant(errorNotice.Format, 3);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(errorNotice.Level, 1);
            owner.EmitSlotKills([0, 1, 2]);
            EmitBranchCall(errorNotice.Call, previous);
            JumpTo(join);
            Mark(normal);
            PrepareSavedNotice(valueNotice, 3);
            owner.EmitSlotKills([0, 1, 2]);
            EmitBranchCall(valueNotice.Call, previous);
            Mark(join);
            ReloadOutgoingY(3, 0);
            owner.EmitFrameReturn(4);

            return true;

            static bool IsForward(
                Expr.Call call,
                string first,
                string second,
                string third
            ) =>
                call.Arguments is [Expr.Variable x, Expr.Variable y, Expr.Variable z]
                && x.Name == first && y.Name == second && z.Name == third;
        }

        private bool TryEmitCheckedGeneratorMap(FunctionDefinition function, int entry)
        {
            if (!function.HasNilTerminatedMapperResult || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom outer }, ..] } row],
                        Tail: Erlang.Pattern.Variable t
                    }, Erlang.Pattern.Variable extra], Body: Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Call { Arguments: [Expr.Variable projected, Expr.Variable context] } convert,
                        Expr.RecordAccess { Value: Expr.Variable record } access]
                        }], Tail: Expr.Call recur
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable kept],
                    Body: Expr.Call again
                },
                { Guard: null, Patterns: [var nil, var ignoredEmpty], Body: var empty },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad, var ignoredFailure], Body: Expr.Call
                    {
                        DynamicRemote: false, Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, Arguments: [
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable invalid] }]
                    }
                }]
                || !IsWildcard(ignored) || !IsWildcard(ignoredEmpty) || !IsWildcard(ignoredFailure)
                || !IsEmptyListPattern(nil) || !IsNilExpression(empty) || IsWildcard(bad) || bad.Name != invalid.Name
                || !DistinctBindings(tail, kept) || !DistinctBindings(t, extra) || context.Name != extra.Name
                || !TryResolveOrdinaryCallTarget(convert, out _) || !Tail(recur, t, extra) || !Tail(again, tail, kept))
            {
                return false;
            }

            var fields = row.Items.Select((field, index) => (field, index)).Skip(1).Where(p => !IsWildcard(p.field)).ToArray();
            if (fields is not [(Erlang.Pattern.Variable value, var member), (Erlang.Pattern.Tuple nested, var part)]
                || ReadSingleTupleField(nested) is not { Field: Erlang.Pattern.Variable item } selected
                || !DistinctBindings(
                    t,
                    extra,
                    value,
                    item
                ) || value.Name != record.Name || item.Name != projected.Name)
            {
                return false;
            }

            int skip = Label();
            int other = Label();
            int malformed = Label();
            int wrongRecord = Label();
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                2,
                outer,
                row.Items.Count
            );
            owner.EmitTuplePart(2, member, 3);
            owner.EmitTuplePart(2, part, 2);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                2,
                selected.Tag,
                nested.Items.Count
            );
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(1, 3);
            owner.EmitTuplePart(2, selected.Index, 0);
            var at = EmitBranchCall(convert, location);
            SaveOutgoingX(0, 0);
            // The access can still raise badrecord. Only its extraction can
            // cross recursion; the guard stays between conversion and recur.
            owner.EmitRecordTest(
                wrongRecord,
                YRegisterTag,
                1,
                Term.A(access.Name),
                access.Arity
            );
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            Call(null, function.Name, 2);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            EmitSavedTuplePart(
                0,
                access.Index,
                XRegisterTag,
                1
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            Mark(skip);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, null);
            Mark(other);
            owner.Op(IsNil, LabelTag, malformed);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(malformed);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ErlangErrorReasons.BadGenerator)), (XRegisterTag, 0));
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            Mark(wrongRecord);
            EmitSavedRecordFailure(access, 1);

            return true;

            bool Tail(Expr.Call call, Erlang.Pattern.Variable list, Erlang.Pattern.Variable capture) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next, Expr.Variable saved] }
                && call.Function == function.Name && next.Name == list.Name && saved.Name == capture.Name;
        }
    }
}
