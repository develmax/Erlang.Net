using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RoutedArm(
            Atom Tag,
            Expr.Call Tail,
            Expr.Call? Project,
            Expr.Call? Insert,
            Term? Constructor,
            Term? Status,
            Term? Default
        );

        private sealed record RoutedLoop(
            Expr.Match Binding,
            Atom RecordTag,
            int Width,
            int Field,
            DictionaryNotice Notice,
            Expr.Case Choice,
            Expr.Call Read,
            RoutedArm Group,
            RoutedArm Pair,
            RoutedArm Value,
            RoutedArm Error
        )
        {
            public IEnumerable<RoutedArm> Arms => [Group, Pair, Value, Error];
        }

        private RoutedLoop? ReadRoutedLoop(FunctionDefinition function)
        {
            if (function.Arity != 5 || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest },
                    Erlang.Pattern.Variable values, Erlang.Pattern.Variable groups, Erlang.Pattern.Variable pairs],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Variable source } binding, var report,
                        Expr.Case { Value: Expr.Call read, Clauses.Count: 4 } choice]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unused, var empty, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c],
                    Body: Expr.Tuple returned
                }]
                || ReadSingleTupleField(tuple) is not { Field: Erlang.Pattern.Variable id } field || source.Name != head.Name
                || !DistinctBindings(
                    state,
                    head,
                    rest,
                    values,
                    groups,
                    pairs,
                    id
                )
                || !IsEmptyListPattern(empty) || !DistinctBindings(a, b, c) || !IndependentVariables(
                    [unused],
                    a,
                    b,
                    c
                )
                || !MatchesVariables(
                    returned.Items,
                    a,
                    b,
                    c
                ) || !MatchesVariables(read.Arguments, state, id)
                || !TryResolveOrdinaryCallTarget(read, out _) || ReadNoticeArguments(report, id.Name) is not { } notice)
            {
                return null;
            }

            Erlang.Pattern.Variable[] outer = [state, head, rest, values, groups, pairs, id];
            RoutedArm? group = null;
            RoutedArm? pair = null;
            RoutedArm? value = null;
            RoutedArm? error = null;
            foreach (var row in choice.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Variable first, ..]
                        } shape], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var created }, ..,
                            Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable s, Expr.Variable t,
                                var outValues, Expr.Variable outGroups, Expr.Variable outPairs]
                            } loop]
                        } sequence
                    }
                    || loop.Function != function.Name || s.Name != state.Name || t.Name != rest.Name
                    || !DistinctBindings([.. outer, first, saved]))
                {
                    return null;
                }

                if (shape.Items is [_, _, Erlang.Pattern.Variable second] && DistinctBindings([.. outer, first, second, saved])
                    && outValues is Expr.Variable old && old.Name == values.Name)
                {
                    if (sequence.Items is [_, Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call add }, _]
                        && DistinctBindings([.. outer, first, second, saved, next]) && MatchesVariables(
                            add.Arguments,
                            second,
                            saved,
                            groups
                        )
                        && TryResolveOrdinaryCallTarget(add, out _) && outGroups.Name == next.Name && outPairs.Name == pairs.Name
                        && ReadProjectionFields(created) is [Expr.Literal ctor, Expr.Literal status, Expr.Variable entry, Expr.Call transform]
                        && entry.Name == first.Name && MatchesVariables(transform.Arguments, head, first)
                        && TryResolveOrdinaryCallTarget(transform, out _))
                    {
                        group = new(
                            tag,
                            loop,
                            transform,
                            add,
                            ctor.Value,
                            status.Value,
                            null
                        );
                        continue;
                    }

                    if (sequence.Items.Count == 2 && created is Expr.Call
                        {
                            Arguments: [Expr.Variable key,
                            Expr.Tuple payload, Expr.Variable acc]
                        } put
                        && key.Name == first.Name && MatchesVariables(payload.Items, second, head) && acc.Name == pairs.Name
                        && outPairs.Name == saved.Name && outGroups.Name == groups.Name && TryResolveOrdinaryCallTarget(put, out _))
                    {
                        pair = new(
                            tag,
                            loop,
                            null,
                            put,
                            null,
                            null,
                            null
                        );
                        continue;
                    }
                }

                if (shape.Items.Count != 2 || sequence.Items.Count != 2 || outPairs.Name != pairs.Name || outGroups.Name != groups.Name
                    || outValues is not Expr.List { Items: [Expr.Variable newItem], Tail: Expr.Variable oldItems }
                    || newItem.Name != saved.Name || oldItems.Name != values.Name
                    || ReadProjectionFields(created) is not [Expr.Literal constructor, var code, var data, var item])
                {
                    return null;
                }

                if (code is Expr.Literal success && data is Expr.Variable info && info.Name == first.Name
                    && item is Expr.Call project && MatchesVariables(project.Arguments, head, first)
                    && TryResolveOrdinaryCallTarget(project, out _))
                {
                    value = new(
                        tag,
                        loop,
                        project,
                        null,
                        constructor.Value,
                        success.Value,
                        null
                    );
                }
                else if (code is Expr.Variable reason && reason.Name == first.Name && data is Expr.Literal absent
                    && item is Expr.Variable retained && retained.Name == head.Name)
                {
                    error = new(
                        tag,
                        loop,
                        null,
                        null,
                        constructor.Value,
                        null,
                        absent.Value
                    );
                }
                else
                {
                    return null;
                }
            }

            return group is null || pair is null || value is null || error is null || group.Tag.Equals(pair.Tag) || value.Tag.Equals(error.Tag)
                ? null
                : new(
                    binding,
                    field.Tag,
                    tuple.Items.Count,
                    field.Index,
                    notice,
                    choice,
                    read,
                    group,
                    pair,
                    value,
                    error
                );
        }

        private bool TryEmitRoutedLists(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            if (function.Arity == 2)
            {
                return TryEmitInputRecordGuard(function);
            }
            if (function.Arity == 3)
            {
                return TryEmitGroupedInsert(function);
            }
            if (ReadRoutedLoop(function) is not { } plan)
            {
                return false;
            }

            int wide = Label();
            int group = Label();
            int pair = Label();
            int narrow = Label();
            int value = Label();
            int error = Label();
            int stop = Label();
            int unmatched = Label();
            int bad = Label();
            owner.EmitNonemptyList(1, stop);
            owner.EmitListParts(
                1,
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                5,
                plan.RecordTag,
                plan.Width
            );
            EmitFrameAllocation(6, 8, ConsHeapWords);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(5, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(4, 4);
            SaveOutgoingX(3, 5);
            SaveOutgoingX(2, 6);
            SaveOutgoingX(0, 7);
            SaveRequestField(5, plan.Field, 1);
            var previous = EmitShortNotice(plan.Notice, 1, location);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(7, 0);
            previous = EmitBranchCall(plan.Read, previous);
            owner.EmitTupleArityDispatch(unmatched, [(2, narrow), (3, wide)]);
            Mark(wide);
            EmitArmSelection(
                plan.Group,
                group,
                plan.Pair,
                pair,
                true
            );
            Mark(group);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 7);
            var mapped = EmitBranchCall(plan.Group.Project!, previous);
            EmitProjectedConstructor(plan.Group, 1);
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                4
            );
            EmitRangeTrim(3, 4);
            EmitBranchCall(plan.Group.Insert!, mapped);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 4);
            Continue(4);
            Mark(pair);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                3,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 4);
            EmitBranchCall(plan.Pair.Insert!, previous);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            Continue(4);
            Mark(narrow);
            EmitArmSelection(
                plan.Value,
                value,
                plan.Error,
                error,
                false
            );
            Mark(value);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 6);
            EmitBranchCall(plan.Value.Project!, previous);
            EmitProjectedConstructor(plan.Value, 0);
            Prepend(6);
            Mark(error);
            EmitOwnedRecordHeap(5 + ConsHeapWords, 0);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(plan.Error.Constructor!);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(plan.Error.Default!);
            owner.Operand(YRegisterTag, 2);
            Prepend(8);
            Mark(stop);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(4, 5);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(unmatched);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));
            EmitTupleFormatFailure(bad, plan.Binding, 5);

            return true;

            void Continue(int slots)
            {
                ReloadOutgoingY(slots - 1, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 5, entry), 5, slots);
            }

            void Prepend(int slots)
            {
                EmitWithSavedTail(0, slots - 2, 2);
                ReloadOutgoingY(slots - 5, 1);
                ReloadOutgoingY(slots - 4, 4);
                ReloadOutgoingY(slots - 3, 3);
                Continue(slots);
            }

            void EmitArmSelection(
                RoutedArm a,
                int first,
                RoutedArm b,
                int second,
                bool extra
            )
            {
                owner.EmitTuplePart(0, 0, 1);
                SaveRequestField(0, 1, 1);
                if (extra)
                {
                    SaveRequestField(0, 2, 0);
                }

                if (CompareAtoms(a.Tag, b.Tag) < 0)
                {
                    owner.EmitAtomSelection(
                        1,
                        unmatched,
                        a.Tag.Name,
                        first,
                        b.Tag.Name,
                        second
                    );
                }
                else
                {
                    owner.EmitAtomSelection(
                        1,
                        unmatched,
                        b.Tag.Name,
                        second,
                        a.Tag.Name,
                        first
                    );
                }
            }

            void EmitProjectedConstructor(RoutedArm arm, int target)
            {
                EmitOwnedRecordHeap(5 + (target == 0 ? ConsHeapWords : 0), 1);
                owner.EmitTupleHeader(XRegisterTag, 4, target);
                owner.LiteralOperand(arm.Constructor!);
                owner.LiteralOperand(arm.Status!);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }
        }

        private bool TryEmitInputRecordGuard(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Tuple outer],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual,
                            Left: Expr.RecordAccess { Value: Expr.Variable nested } header, Right: Expr.Literal { Value: Atom tag }
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso,
                            Left: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.RecordAccess { Value: Expr.Variable tested } kind, Right: Expr.Literal { Value: Atom type }
                            },
                            Right: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.RecordAccess { Value: Expr.Variable read } data] } check
                        }
                    },
                    Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable from, Fields: [{ Index: var first, Value: Expr.Literal literal },
                        { Index: var second, Value: Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable argument } input] } project }]
                    } update
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable fallback, Erlang.Pattern.Variable unused], Body: Expr.Variable retained }]
                || ReadSingleTupleField(outer) is not { Field: Erlang.Pattern.Variable member } field || !DistinctBindings(source, member)
                || nested.Name != member.Name || tested.Name != source.Name || read.Name != source.Name
                || from.Name != source.Name || argument.Name != source.Name || fallback.Name != retained.Name || IsWildcard(fallback)
                || unused.Name == fallback.Name || !owner.ResolvesErlangBif(check) || !TryResolveOrdinaryCallTarget(project, out _)
                || first >= second || update.Arity >= RecordUpdateArityLimit || first < 1 || second >= update.Arity || data.Index != input.Index
                || new[] { kind, data, input }.Any(access => access.Name != update.Name || access.Arity != update.Arity)
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, call) => ReadRoutedLoop(caller) is { } loop
                    && loop.RecordTag.Name == update.Name && loop.Width == update.Arity
                    && loop.Arms.Any(arm => ReferenceEquals(call, arm.Project))
                ))
            {
                return false;
            }

            int leave = Label();
            owner.EmitRecordTest(
                leave,
                XRegisterTag,
                1,
                field.Tag,
                outer.Items.Count
            );
            owner.EmitTuplePart(1, field.Index, 1);
            owner.EmitRecordTest(
                leave,
                XRegisterTag,
                1,
                Term.A(header.Name),
                header.Arity
            );
            owner.EmitTuplePart(1, header.Index, 1);
            owner.EmitAtomTest(1, tag.Name, leave);
            owner.EmitTuplePart(0, kind.Index, 1);
            owner.EmitAtomTest(1, type.Name, leave);
            owner.EmitTuplePart(0, data.Index, 1);
            owner.Op(IsList, LabelTag, leave);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(project, location);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                0,
                [(first, 0, 0, literal.Value), (second, XRegisterTag, 0, null)]
            );
            owner.EmitFrameReturn(1);
            Mark(leave);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitGroupedInsert(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, 3)) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable item, Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable current] }], Tail: Erlang.Pattern.Variable rest
                    }],
                    Guard: null, Body: Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Variable k,
                        Expr.List { Items: [Expr.Variable v], Tail: Expr.Variable existing }]
                        }], Tail: Expr.Variable remaining
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] }], Tail: Erlang.Pattern.Variable tail
                    }],
                    Guard: null, Body: Expr.List
                    {
                        Items: [Expr.Tuple retained],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recurse
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Variable newKey, Erlang.Pattern.Variable newItem, var nil], Guard: null,
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Variable added,
                        Expr.List { Items: [Expr.Variable initial], Tail: null }]
                        }], Tail: null
                    }
                }]
                || !DistinctBindings(
                    key,
                    item,
                    current,
                    rest
                ) || same.Name != key.Name || k.Name != key.Name || v.Name != item.Name
                || existing.Name != current.Name || remaining.Name != rest.Name || !DistinctBindings(
                    a,
                    b,
                    x,
                    y,
                    tail
                )
                || !MatchesVariables(retained.Items, x, y) || recurse.Function != function.Name || !MatchesVariables(
                    recurse.Arguments,
                    a,
                    b,
                    tail
                )
                || !DistinctBindings(newKey, newItem) || !IsEmptyListPattern(nil) || newKey.Name != added.Name || newItem.Name != initial.Name
                || !HasOnlyLocalCalls(function, 3, (caller, call) => ReferenceEquals(call, recurse) || IsSeededInsert(caller, call)))
            {
                return false;
            }

            int next = Label();
            int fresh = Label();
            owner.EmitNonemptyList(2, fresh);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitTuplePart(3, 0, 4);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            EmitInsertion(true);
            Mark(next);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            EmitBranchCall(recurse, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(fresh);
            EmitInsertion(false);

            return true;

            void EmitInsertion(bool update)
            {
                EmitOwnedRecordHeap(3 + 2 * ConsHeapWords, update ? 4 : 2);
                if (update)
                {
                    owner.EmitTuplePart(3, 1, 3);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), update ? 3 : null, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), update ? 2 : null, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }

            bool IsSeededInsert(FunctionDefinition caller, Expr.Call call)
            {
                if (ReadRoutedLoop(caller) is not { } loop)
                {
                    return false;
                }

                int index = ReferenceEquals(call, loop.Group.Insert) ? 3 : ReferenceEquals(call, loop.Pair.Insert) ? 4 : -1;

                return index >= 0 && HasOnlyLocalCalls(
                    caller,
                    5,
                    (source, invocation) =>
                    source == caller ? loop.Arms.Any(arm => ReferenceEquals(invocation, arm.Tail))
                        : IsNilExpression(invocation.Arguments[index])
                );
            }
        }
    }
}
