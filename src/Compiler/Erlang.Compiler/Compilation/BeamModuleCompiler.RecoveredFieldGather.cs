using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecoveredPrefixEffect(
            Expr.Call Lookup,
            Expr.RecordAccess Field,
            Term Key,
            Term Match,
            Expr.Call Read,
            Expr.RecordAccess Other,
            Term Selector,
            Expr.Case Choice,
            Atom Absent,
            Term[] Prefix,
            Expr.Call Convert,
            Atom Outer,
            Atom Inner,
            Expr.Call Report,
            Term Text,
            Expr.Call Notify,
            Atom Tag
        );

        private RecoveredPrefixEffect? ReadRecoveredPrefixEffect(Expr expression, Erlang.Pattern.Variable input, Expr.RecordAccess data)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [var option, Expr.RecordAccess field] } lookup, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal code, Erlang.Pattern.Variable ignored] }],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var selector, Expr.RecordAccess other] } read,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var same },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: > 0, Tail: Erlang.Pattern.Variable suffix } list],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable value, Value: Expr.Case
                                        {
                                            Value: Expr.Catch { Operand: Expr.Call convert },
                                            Clauses: [
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                                {
                                                    Items: [Erlang.Pattern.Literal { Value: Atom outer },
                                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, var any] }]
                                                }],
                                                Body: Expr.Variable fallback
                                            },
                                            { Guard: null, Patterns: [Erlang.Pattern.Variable passed], Body: Expr.Variable unchanged }]
                                        }
                                    },
                                    Expr.Call report, Expr.Call notify, var returned]
                                }
                            }]
                        } choice
                    },
                    { Guard: null, Patterns: [var empty], Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.RecordAccess original] } }]
                }
                || !IsWildcard(empty) || !IsWildcard(any) || !SameRecord(data, field) || !SameRecord(data, other) || !SameField(data, original)
                || !IsRecordReply(same, tag, data) || !IsRecordReply(returned, tag, data)
                || !DistinctBindings(input, suffix, value) || !DistinctBindings(input, suffix, passed) || !IndependentVariables(
                    [ignored],
                    input,
                    suffix,
                    value
                )
                || !IndependentVariables(
                    [ignored],
                    input,
                    suffix,
                    passed
                )
                || list.Items.Any(p => p is not Erlang.Pattern.Literal)
                || !TryFoldSourceConstant(option, out var firstKey) || !TryFoldSourceConstant(selector, out var nextKey)
                || !MatchesVariables(convert.Arguments, suffix) || suffix.Name != fallback.Name || passed.Name != unchanged.Name
                || !MatchesVariables(notify.Arguments, input, value) || ReadTrailingFieldConstant(report, input, value) is not { } text
                || !new[] { lookup, read, convert, notify }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return null;

            return new(
                lookup,
                field,
                firstKey,
                code.Value,
                read,
                other,
                nextKey,
                choice,
                absent,
                list.Items.Cast<Erlang.Pattern.Literal>().Select(item => item.Value).ToArray(),
                convert,
                outer,
                inner,
                report,
                text,
                notify,
                tag
            );
        }

        private Term? ReadTrailingFieldConstant(Expr.Call call, Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable item) =>
            call.Arguments is [Expr.Variable root, Expr.Variable arg, var constant] && root.Name == receiver.Name && arg.Name == item.Name
            && TryResolveOrdinaryCallTarget(call, out _) && TryFoldSourceConstant(constant, out var value) ? value : null;

        private void EmitRecoveredPrefixEffect(
            RecoveredPrefixEffect plan,
            int receiver,
            int invalid,
            BeamSourceLocation previous,
            Action<int, int> reply
        )
        {
            int handler = Label();
            int identity = Label();
            int join = Label();
            int scalar = Label();
            int done = Label();
            int token = receiver + 1;
            int saved = receiver - 1;
            owner.EmitTuplePart(
                receiver,
                plan.Field.Index,
                1,
                YRegisterTag
            );
            ClearDetailSlots(token);
            owner.EmitConstant(plan.Key, 0);
            var at = EmitBranchCall(plan.Lookup, previous);
            EmitTupleArityGuard(0, 2, done);
            owner.EmitTuplePart(0, 0, 0);
            owner.Op(ExactEqualTest, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Match);
            owner.EmitTuplePart(
                receiver,
                plan.Other.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(plan.Selector, 0);
            at = EmitBranchCall(plan.Read, at);
            for (int i = 0; i < plan.Prefix.Length; i++)
            {
                int xs = i == 0 ? 0 : 2;
                owner.EmitNonemptyList(xs, i == 0 ? scalar : invalid);
                bool last = i + 1 == plan.Prefix.Length;
                owner.EmitListParts(
                    xs,
                    XRegisterTag,
                    1,
                    last ? YRegisterTag : XRegisterTag,
                    last ? saved : 2
                );
                owner.Op(ExactEqualTest, LabelTag, invalid);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(plan.Prefix[i]);
            }

            owner.Op(CatchEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(saved, 0);
            at = EmitBranchCall(plan.Convert, at);
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, token);
            EmitDetailRecordTest(
                0,
                2,
                plan.Outer,
                identity
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitDetailRecordTest(
                1,
                2,
                plan.Inner,
                identity
            );
            owner.MoveRegister(
                YRegisterTag,
                saved,
                YRegisterTag,
                token
            );
            JumpTo(join);
            Mark(identity);
            SaveOutgoingX(0, token);
            Mark(join);
            ReloadOutgoingY(token, 1);
            owner.EmitConstant(plan.Text, 2);
            EmitRangeTrim(receiver, 2);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(plan.Report, at);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(plan.Notify, at);
            reply(0, 1);
            Mark(scalar);
            owner.EmitAtomTest(0, plan.Absent.Name, invalid);
            Mark(done);
            reply(receiver, token + 1);
        }

        private bool TryEmitRecoveredFieldGather(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var key, Expr.RecordAccess { Value: Expr.Variable root } data, var initial] } select,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: var recovered },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Sequence
                                {
                                    Items: var items and [..,
                            Expr.Case
                                    {
                                        Value: Expr.Call check, Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }], Body: Expr.Sequence
                                            {
                                                Items: [
                                    Expr.Call changed, Expr.Tuple
                                                {
                                                    Items: [Expr.Literal { Value: Atom reply }, Expr.List
                                                    {
                                                        Items: [Expr.Tuple
                                                        {
                                                            Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple
                                                            {
                                                                Items: [
                                            var before, Expr.RecordAccess extra, var after]
                                                            }]
                                                        }], Tail: Expr.RecordAccess tail
                                                    }]
                                                }]
                                            }
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }], Body: Expr.Sequence
                                            {
                                                Items: [
                                    Expr.Call preserved, Expr.Call finish, var unchanged]
                                            }
                                        }]
                                    } decision]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(input, value) || input.Name != root.Name || yes.Equals(no)
                || !TryResolveOrdinaryCallTarget(select, out _) || !TryResolveOrdinaryCallTarget(check, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || !TryFoldSourceConstant(key, out var name)
                || !TryFoldSourceConstant(initial, out var fallback) || !TryFoldSourceConstant(before, out var prefix)
                || !TryFoldSourceConstant(after, out var suffix) || !SameRecord(data, extra) || !SameField(data, tail)
                || ReadRecoveredPrefixEffect(recovered, input, data) is not { } recovery
                || ReadCheckedFieldGather(items.SkipLast(1), input, value) is not { } plan || !SameRecord(data, plan.Receiver)
                || ReadTrailingFieldConstant(changed, input, value) is not { } text || ReadTrailingFieldConstant(preserved, input, value) is not { } keep
                || !IsRecordReply(unchanged, recovery.Tag, data) || check.Arguments.Count >= FirstReservedXRegister
                || !MatchesVariables(check.Arguments, [input, value, plan.Value, .. plan.Steps.Select(p => p.Output)])
                || !MatchesVariables(finish.Arguments, [.. plan.Steps.Select(p => p.Output), value, plan.Value]))
                return false;

            int alternative = Label();
            int replace = Label();
            int leave = Label();
            int badPrefix = Label();
            int invalid = Label();
            int badPair = Label();
            int badRecord = Label();
            int count = plan.Steps.Length;
            int receiver = count + 1;
            int context = receiver + 1;
            int frame = context + 1;
            owner.EmitRecordTest(
                badRecord,
                XRegisterTag,
                0,
                Term.A(data.Name),
                data.Arity
            );
            EmitFrameAllocation(1, frame);
            owner.EmitSlotKills([.. Enumerable.Range(0, receiver), context]);
            SaveOutgoingX(0, receiver);
            owner.EmitTuplePart(0, data.Index, 1);
            owner.EmitConstant(fallback, 2);
            owner.EmitConstant(name, 0);
            var at = EmitBranchCall(select, location);
            SaveOutgoingX(0, context);
            owner.EmitAtomTest(0, missing.Name, alternative);
            EmitRecoveredPrefixEffect(
                recovery,
                receiver,
                badPrefix,
                at,
                Reply
            );
            Mark(alternative);
            at = EmitCheckedFieldGather(
                plan,
                receiver,
                count,
                badPair,
                false,
                at
            );
            owner.Op(GetTupleElement, YRegisterTag, count);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, count);
            int last = check.Arguments.Count - 1;
            for (int slot = 2; slot < count; slot++)
                ReloadOutgoingY(slot, count - slot + 2);

            ReloadOutgoingY(count, 2);
            ReloadOutgoingY(receiver, last);
            ReloadOutgoingY(context, 1);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, last - 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, last);
            at = EmitBranchCall(check, at);
            EmitTagPair(
                0,
                yes,
                replace,
                no,
                leave,
                invalid
            );
            Mark(replace);
            ReloadOutgoingY(context, 1);
            owner.EmitConstant(text, 2);
            Retain();
            ReloadOutgoingY(0, 0);
            EmitBranchCall(changed, at);
            EmitOwnedRecordHeap(4 + 3 + ConsHeapWords + 3, 0);
            owner.EmitTuplePart(
                0,
                data.Index,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                extra.Index,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(prefix);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(suffix);
            owner.EmitTagMatchTuple(1, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 1));
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(reply.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);
            Mark(leave);
            ReloadOutgoingY(context, 1);
            owner.EmitConstant(keep, 2);
            ReloadOutgoingY(receiver, 0);
            at = EmitBranchCall(preserved, at);
            var moves = Enumerable.Range(0, count).Select(i => (i, count - i - 1)).ToList();
            moves.Add((count, context));
            moves.Add((count + 1, count));
            owner.EmitOrderedTailMoves([], [], moves);
            Retain();
            EmitBranchCall(finish, at);
            Reply(0, 1);
            Mark(badPrefix);
            EmitCaseEnd(CaseSourceLocation(recovery.Choice));
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));
            EmitBinaryDetailBadMatch(badPair, plan.Check, plan.Read);
            EmitCheckedResultRecordFailure(badRecord, new BeamSourceLocation(data.PreprocessorFile ?? location.File, data.SourceLine));

            return true;

            void Retain()
            {
                owner.MoveRegister(
                    YRegisterTag,
                    receiver,
                    YRegisterTag,
                    context
                );
                EmitRangeTrim(context, 1);
            }

            void Reply(int slot, int size)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTuplePart(
                    slot,
                    data.Index,
                    0,
                    YRegisterTag
                );
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(recovery.Tag.Name)), (XRegisterTag, 0));
                owner.EmitFrameReturn(size);
            }
        }
    }
}
