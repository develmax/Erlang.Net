using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FlagAction(Expr.RecordAccess Test, Expr.RecordAccess? Field, Expr.Call Effect);

        private static bool SameFieldOwner(Expr.RecordAccess a, Expr.RecordAccess b) =>
            a.Value is Expr.Variable left && b.Value is Expr.Variable right && left.Name == right.Name && a.Name == b.Name && a.Arity == b.Arity;

        private FlagAction? ReadFlagAction(
            Expr source,
            Erlang.Pattern.Variable data,
            Erlang.Pattern.Variable state,
            bool inverse
        )
        {
            if (source is not Expr.If
                {
                    Clauses: [
                    { Patterns: [], Guard: Expr.RecordAccess { Value: Expr.Variable input } check, Body: var one },
                    { Patterns: [], Guard: var guard, Body: var two }]
                } || !IsDefaultGuard(guard)
                || state.Name != input.Name || !TryFoldSourceConstant(inverse ? one : two, out _)
                || (inverse ? two : one) is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }
            if (call.Arguments is [Expr.RecordAccess field, Expr.Variable argument] && argument.Name == data.Name
                && SameFieldOwner(field, check) && field.SourceLine > 0)
            {
                return new(check, field, call);
            }

            return !inverse && MatchesVariables(call.Arguments, data) ? new(check, null, call) : null;
        }

        private void EmitFlagTest(
            Expr.RecordAccess check,
            int tag,
            int input,
            int result,
            int miss,
            bool inverse = false,
            bool known = false
        )
        {
            if (!known)
            {
                owner.EmitRecordTest(
                    miss,
                    tag,
                    input,
                    Term.A(check.Name),
                    check.Arity
                );
            }
            owner.EmitTuplePart(
                input,
                check.Index,
                result,
                tag
            );
            owner.Op(inverse ? ExactNotEqualTest : ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, result);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
        }

        private CursorBlock DeferredBadRecord(
            CursorFlow flow,
            Expr.RecordAccess field,
            int tag,
            int index
        )
        {
            var block = new CursorBlock(() =>
            {
                owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
                owner.Op(BadRecord, tag, index);
            })
            { Incoming = true };
            flow.Fail(block);

            return block;
        }

        private sealed record PresenceTest(Expr.RecordAccess Flag, Term Missing);

        private static PresenceTest? ReadPresenceTest(Expr? guard, string tested, Expr.RecordAccess read)
        {
            if (guard is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var first, Right: var second
                    }, Right: Expr.RecordAccess flag
                }
                || !SameFieldOwner(read, flag) || ReadConstantComparison(first, tested, false) is not Nil
                || ReadConstantComparison(second, tested, false) is not { } missing)
            {
                return null;
            }

            return new(flag, missing);
        }

        private void EmitPresenceTest(
            PresenceTest test,
            int slot,
            int scratch,
            int miss,
            bool known = false
        )
        {
            owner.Op(ExactNotEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Op(ExactNotEqualTest, LabelTag, miss);
            owner.EmitTypedRegister(0, NonNilTypeBits);
            owner.LiteralOperand(test.Missing);
            EmitFlagTest(
                test.Flag,
                YRegisterTag,
                slot,
                scratch,
                miss,
                known: known
            );
        }

        private sealed record ArithmeticWrite(Expr.RecordAccess Read, Expr.Binary Operation, Integer Step);

        private static ArithmeticWrite? ReadArithmeticWrite(Expr expression, Expr.RecordAccess read, Erlang.Pattern.Variable item)
        {
            if (expression is not Expr.RecordUpdate
                {
                    Value: Expr.Variable source, Fields: [
                        {
                            Index: var field, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                Left: Expr.Variable value, Right: Expr.Literal { Value: Integer step }
                            } operation
                        }]
                } write
                || read.Value is not Expr.Variable input || input.Name != source.Name || value.Name != item.Name || field != read.Index
                || write.Name != read.Name || write.Arity != read.Arity || write.Arity >= RecordUpdateArityLimit)
            {
                return null;
            }

            return new(read, operation, step);
        }

        private void EmitArithmeticWrite(
            ArithmeticWrite update,
            int fieldSlot,
            int stateSlot,
            int size,
            BeamSourceLocation at
        )
        {
            owner.EmitArithmeticLine(update.Operation.SourceLine, ref at);
            EmitCheckedArithmetic(update.Operation.Operator, 0);
            owner.Operand(YRegisterTag, fieldSlot);
            owner.LiteralOperand(update.Step);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(update.Read.Arity + 1, 1);
            EmitStackRecordUpdate(
                update.Read.Arity,
                stateSlot,
                false,
                (update.Read.Index, XRegisterTag, 0, NumberTypeBits)
            );
            owner.EmitFrameReturn(size);
        }

        private static void LinkContextBlock(CursorFlow flow, CursorBlock block, Action emit)
        {
            block.Emit = emit;
            flow.Place(block);
        }

        private bool PlanConditionalWrite(
            Expr[] items,
            Erlang.Pattern.Variable data,
            Erlang.Pattern.Variable state,
            CursorFlow flow,
            CursorBlock entry
        )
        {
            if (items is not [Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: var selector },
                    Expr.If
                {
                    Clauses: [
                    {
                        Patterns: [], Guard: var guard, Body: Expr.Sequence
                        {
                            Items: [..,
                        Expr.Match { Pattern: Erlang.Pattern.Variable amount, Value: Expr.RecordAccess { Value: Expr.Variable source } read },
                        Expr.Call { Arguments: [Expr.Variable input, Expr.Variable arg] } effect, var update]
                        } actions
                    },
                    { Patterns: [], Guard: var otherwise, Body: Expr.Variable original }]
                }]
                || !DistinctBindings(
                    data,
                    state,
                    value,
                    amount
                ) || !IsDefaultGuard(otherwise)
                || source.Name != state.Name || original.Name != state.Name || input.Name != amount.Name
                || ReadContextLookup(selector, data) is not { } choose || ReadPresenceTest(guard, value.Name, read) is not { } test
                || !TryResolveOrdinaryCallTarget(effect, out _) || ReadArithmeticWrite(update, read, amount) is not { } write)
            {
                return false;
            }
            ContextLookup? extra = null;
            if (actions.Items.Count == 4 && actions.Items[0] is Expr.Match { Pattern: Erlang.Pattern.Variable other, Value: var query }
                && DistinctBindings(
                    data,
                    state,
                    value,
                    amount,
                    other
                ) && other.Name == arg.Name
                && ReadContextLookup(query, data) is { } project)
            {
                extra = project;
            }
            else if (actions.Items.Count != 3 || arg.Name != value.Name)
            {
                return false;
            }

            int stateSlot = extra is null ? 1 : 0;
            int saved = 1 - stateSlot;
            var done = new CursorBlock { Incoming = true };
            LinkContextBlock(
                flow,
                entry,
                () =>
            {
                EmitFrameAllocation(3, 2);
                if (extra is null)
                {
                    EmitFrameInitialization(0, 1);
                    SaveOutgoingX(2, 1);
                }
                else
                {
                    SaveOutgoingX(2, 0);
                    SaveOutgoingX(1, 1);
                }
                var at = EmitContextLookup(choose, location);
                EmitPresenceTest(
                    test,
                    stateSlot,
                    stateSlot,
                    done.Label
                );
                if (extra is not null)
                {
                    ReloadOutgoingY(saved, 1);
                    owner.EmitSlotKills([saved]);
                    at = EmitContextLookup(extra, at);
                }
                EmitSavedTupleField(
                    YRegisterTag,
                    stateSlot,
                    read.Index,
                    saved
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(saved, 0);
                at = EmitBranchCall(effect, at);
                EmitArithmeticWrite(
                    write,
                    saved,
                    stateSlot,
                    2,
                    at
                );
            }
            );
            LinkContextBlock(flow, done, () =>
            {
                ReloadOutgoingY(stateSlot, 0);
                owner.EmitFrameReturn(2);
            });

            return true;
        }

        private bool PlanFlagEvent(
            Expr[] items,
            Erlang.Pattern.Variable data,
            Erlang.Pattern.Variable state,
            CursorFlow flow,
            CursorBlock entry
        )
        {
            if (items is [var source, Expr.Variable final] && state.Name == final.Name
                && ReadFlagAction(
                    source,
                    data,
                    state,
                    false
                ) is { Field: { } field } flag)
            {
                var done = new CursorBlock { Incoming = true };
                LinkContextBlock(
                    flow,
                    entry,
                    () =>
                {
                    EmitFrameAllocation(3, 1);
                    SaveOutgoingX(2, 0);
                    EmitFlagTest(
                        flag.Test,
                        XRegisterTag,
                        2,
                        0,
                        done.Label
                    );
                    owner.EmitTuplePart(2, field.Index, 0);
                    EmitBranchCall(flag.Effect, location);
                }
                );
                LinkContextBlock(flow, done, () =>
                {
                    ReloadOutgoingY(0, 0);
                    owner.EmitFrameReturn(1);
                });

                return true;
            }

            if (items is not [var test, Expr.Call { Arguments: [var read, Expr.Variable parameter] } effect, Expr.Variable original]
                || original.Name != state.Name || parameter.Name != state.Name || !TryResolveOrdinaryCallTarget(effect, out _)
                || ReadFlagAction(
                    test,
                    data,
                    state,
                    true
                ) is not { Field: { } access } inverse
                || ReadContextLookup(read, data) is not { } lookup)
            {
                return false;
            }
            var join = new CursorBlock { Incoming = true };
            var bad = DeferredBadRecord(
                flow,
                access,
                XRegisterTag,
                2
            );
            LinkContextBlock(
                flow,
                entry,
                () =>
            {
                owner.EmitRecordTest(
                    bad.Label,
                    XRegisterTag,
                    2,
                    Term.A(access.Name),
                    access.Arity
                );
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                EmitFlagTest(
                    inverse.Test,
                    XRegisterTag,
                    2,
                    0,
                    join.Label,
                    inverse: true,
                    known: true
                );
                owner.EmitTuplePart(2, access.Index, 0);
                EmitBranchCall(inverse.Effect, location);
            }
            );
            LinkContextBlock(
                flow,
                join,
                () =>
            {
                ReloadOutgoingY(1, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                var at = EmitContextLookup(lookup, location);
                ReloadOutgoingY(0, 1);
                EmitBranchCall(effect, at);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }
            );

            return true;
        }

        private bool PlanFlagChoice(
            Expr[] items,
            Erlang.Pattern.Variable data,
            Erlang.Pattern.Variable state,
            CursorFlow flow,
            CursorBlock entry
        )
        {
            if (items is not [Expr.Case
                {
                    Value: var select, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                        Body: Expr.Sequence { Items: [var positive, Expr.Variable returned] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable status],
                        Body: Expr.Sequence { Items: [var negative, Expr.Call final, Expr.Variable same] }
                    }]
                }]
                || returned.Name != state.Name || same.Name != state.Name || !DistinctBindings(data, state, status)
                || ReadContextLookup(select, data) is not { } choose
                || ReadFlagAction(
                    positive,
                    data,
                    state,
                    false
                ) is not { Field: null } success
                || ReadFlagAction(
                    negative,
                    data,
                    state,
                    true
                ) is not { Field: { } read } alternate
                || !MatchesVariables(
                    final.Arguments,
                    status,
                    data,
                    state
                ) || !TryResolveOrdinaryCallTarget(final, out _))
            {
                return false;
            }

            var done = new CursorBlock { Incoming = true };
            var other = new CursorBlock { Incoming = true };
            var join = new CursorBlock { Incoming = true };
            var bad = DeferredBadRecord(
                flow,
                read,
                YRegisterTag,
                1
            );
            LinkContextBlock(
                flow,
                entry,
                () =>
            {
                EmitFrameAllocation(3, 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
                var at = EmitContextLookup(choose, location);
                SaveOutgoingX(0, 0);
                owner.EmitAtomTest(0, accepted.Name, other.Label);
                EmitFlagTest(
                    success.Test,
                    YRegisterTag,
                    1,
                    0,
                    done.Label
                );
                ReloadOutgoingY(2, 0);
                owner.EmitSlotKills([0, 2]);
                EmitBranchCall(success.Effect, at);
            }
            );
            LinkContextBlock(flow, done, () =>
            {
                ReloadOutgoingY(1, 0);
                owner.EmitFrameReturn(3);
            });
            LinkContextBlock(
                flow,
                other,
                () =>
            {
                owner.EmitRecordTest(
                    bad.Label,
                    YRegisterTag,
                    1,
                    Term.A(read.Name),
                    read.Arity
                );
                EmitFlagTest(
                    alternate.Test,
                    YRegisterTag,
                    1,
                    0,
                    join.Label,
                    inverse: true,
                    known: true
                );
                owner.EmitTuplePart(
                    1,
                    read.Index,
                    0,
                    YRegisterTag
                );
                ReloadOutgoingY(2, 1);
                EmitBranchCall(alternate.Effect, location);
            }
            );
            LinkContextBlock(
                flow,
                join,
                () =>
            {
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                ReloadOutgoingY(0, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 1);
                EmitBranchCall(final, location);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }
            );

            return true;
        }

        private bool PlanReasonWrite(
            Expr[] items,
            Erlang.Pattern.Variable data,
            Erlang.Pattern.Variable state,
            CursorFlow flow,
            CursorBlock entry
        )
        {
            if (items is not [Expr.Match { Pattern: Erlang.Pattern.Variable amount, Value: Expr.RecordAccess { Value: Expr.Variable source } read },
                    Expr.Case
                {
                    Value: var reason, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var first },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable status], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable description, Value: var query },
                            Expr.If
                            {
                                Clauses: [{ Patterns: [], Guard: var guard, Body: Expr.Call report },
                                { Patterns: [], Guard: var otherwise, Body: Expr.Sequence { Items: [Expr.Call begin, Expr.Call alternative] } }]
                            },
                            var second]
                        }
                    }]
                }]
                || !DistinctBindings(
                    data,
                    state,
                    amount,
                    status,
                    description
                ) || source.Name != state.Name || read.SourceLine <= 0
                || !IsDefaultGuard(otherwise) || ReadPresenceTest(guard, description.Name, read) is not { } test
                || ReadArithmeticWrite(first, read, amount) is not { } early || ReadArithmeticWrite(second, read, amount) is not { } late
                || ReadContextLookup(reason, data) is not { } choose || ReadContextLookup(query, data) is not { } detail
                || !MatchesVariables(
                    report.Arguments,
                    amount,
                    status,
                    state
                ) || !MatchesVariables(begin.Arguments, amount, description)
                || !MatchesVariables(
                    alternative.Arguments,
                    amount,
                    status,
                    state
                )
                || new[] { report, begin, alternative }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }
            var bad = DeferredBadRecord(
                flow,
                read,
                XRegisterTag,
                2
            );
            var details = new CursorBlock { Incoming = true };
            var other = new CursorBlock { Incoming = true };
            var join = new CursorBlock { Incoming = true };
            LinkContextBlock(
                flow,
                entry,
                () =>
            {
                owner.EmitRecordTest(
                    bad.Label,
                    XRegisterTag,
                    2,
                    Term.A(read.Name),
                    read.Arity
                );
                EmitFrameAllocation(3, 4);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(2, 2);
                SaveOutgoingX(1, 3);
                var at = EmitContextLookup(choose, location);
                EmitSavedTupleField(
                    YRegisterTag,
                    2,
                    read.Index,
                    1
                );
                SaveOutgoingX(0, 0);
                owner.EmitAtomTest(0, key.Name, details.Label);
                EmitArithmeticWrite(
                    early,
                    1,
                    2,
                    4,
                    at
                );
            }
            );
            LinkContextBlock(
                flow,
                details,
                () =>
            {
                ReloadOutgoingY(3, 1);
                owner.EmitSlotKills([3]);
                var at = EmitContextLookup(detail, location);
                EmitPresenceTest(
                    test,
                    2,
                    1,
                    other.Label,
                    known: true
                );
                EmitReport(report, at);
                JumpTo(join.Label);
            }
            );
            LinkContextBlock(
                flow,
                other,
                () =>
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(1, 0);
                EmitReport(alternative, EmitBranchCall(begin, location));
            }
            );
            LinkContextBlock(flow, join, () => EmitArithmeticWrite(
                late,
                1,
                2,
                4,
                location
            ));

            return true;

            void EmitReport(Expr.Call call, BeamSourceLocation at)
            {
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(2, 2);
                owner.EmitSlotKills([0]);
                ReloadOutgoingY(1, 0);
                EmitBranchCall(call, at);
            }
        }

        private bool TryEmitStateBranches(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 3 || function.Clauses.Count < 2)
            {
                return false;
            }
            var branches = new SortedDictionary<Atom, (Clause Clause, CursorBlock Entry)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var branch in function.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, _, _] }
                    || !branches.TryAdd(tag, (branch, new CursorBlock { Incoming = true })))
                {
                    return false;
                }
            }

            var flow = new CursorFlow();
            flow.Place(new CursorBlock(() => owner.EmitMembershipSelect(0, failure, branches.Select(pair => ((Term)pair.Key, pair.Value.Entry.Label)))));
            foreach (var (branch, entry) in branches.Values.Reverse())
            {
                if (branch is not { Patterns: [_, Erlang.Pattern.Variable data, Erlang.Pattern.Variable state], Body: Expr.Sequence sequence }
                    || !DistinctBindings(data, state))
                {
                    return false;
                }
                var items = sequence.Items.SkipWhile(item => item is Expr.Literal).ToArray();
                if (!PlanConditionalWrite(
                    items,
                    data,
                    state,
                    flow,
                    entry
                ) && !PlanReasonWrite(
                    items,
                    data,
                    state,
                    flow,
                    entry
                )
                    && !PlanFlagChoice(
                        items,
                        data,
                        state,
                        flow,
                        entry
                    ) && !PlanFlagEvent(
                        items,
                        data,
                        state,
                        flow,
                        entry
                    ))
                {
                    return false;
                }
            }

            return flow.Write(this);
        }
    }
}
