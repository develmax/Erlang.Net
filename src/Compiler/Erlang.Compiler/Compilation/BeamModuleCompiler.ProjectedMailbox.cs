using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PrefixedTail(Expr.Call Target, Term Head);

        private PrefixedTail? ReadPrefixedTail(
            Clause row,
            string flag,
            Erlang.Pattern.Variable receiver,
            Erlang.Pattern.Variable extra,
            Erlang.Pattern.Variable rest
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom value }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable input, Expr.Variable data, Expr.List
                        {
                            Items: [var expression], Tail: Expr.Variable list
                        }]
                    } call
                }
                || flag != value.Name || receiver.Name != input.Name || extra.Name != data.Name || rest.Name != list.Name
                || !TryFoldSourceConstant(expression, out var literal) || !TryResolveOrdinaryCallTarget(call, out var target))
            {
                return null;
            }

            return new(call with { Module = target }, literal);
        }

        private void EmitPrefixedTail(PrefixedTail plan, BeamSourceLocation previous)
        {
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.LiteralOperand(plan.Head), 2, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitFrameInitialization(0, 1);
            ReloadOutgoingY(4, 0);
            EmitBranchCall(plan.Target, previous);
        }

        private bool TryEmitProjectedMailbox(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable port],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable limit, Value: Expr.Call delay },
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable peer, var module, var name, var arguments, Expr.Variable time]
                            } producer,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                    Erlang.Pattern.Variable input, Erlang.Pattern.Variable data]
                                }], Body: Expr.Case
                                {
                                    Value: Expr.Call interpret, Clauses: [var unary, var stream]
                                } nested
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                        Erlang.Pattern.Literal { Value: Atom signal }, Erlang.Pattern.Variable same, Erlang.Pattern.Variable reason]
                                }],
                                Body: Expr.Sequence { Items: [var effect, var failure] }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom expired }], Body: Expr.Sequence
                                {
                                    Items: [
                                    var ignored, Expr.Call { Arguments: [Expr.Variable receiver, var code, var extra] } notify,
                                    Expr.Call { Arguments: [Expr.RecordAccess left, Expr.RecordAccess right] } done,
                                    var cleanup, var last]
                                }
                            }]
                        } outer]
                    }
                }]
                || !TryReadPatternAlias(alias, out var record, out var shape)
                || shape is not Erlang.Pattern.Tuple recordTuple || !ReadOnlyField(recordTuple, out int index, out var tag)
                || recordTuple.Items[index] is not Erlang.Pattern.Variable context || !MatchesVariables(delay.Arguments, context)
                || !TryResolveOrdinaryCallTarget(delay, out var delayModule)
                || peer.Name != port.Name || time.Name != limit.Name || receiver.Name != record.Name
                || !TryFoldSourceConstant(module, out var m) || !TryFoldSourceConstant(name, out var n)
                || !TryFoldSourceConstant(arguments, out var list) || !HasOrdinaryClosedTryTarget(producer)
                || !MatchesVariables(interpret.Arguments, input) || !TryResolveOrdinaryCallTarget(interpret, out var decoder)
                || same.Name != port.Name || ReadFeedbackEffect(effect) is not { } failed
                || ReadProjectedFeedback(
                    failure,
                    record,
                    reason,
                    true
                ) is not { } rejected
                || ReadIgnoredFeedbackCall(ignored, port) is not { } close
                || !TryResolveOrdinaryCallTarget(notify, out var notifier)
                || !TryFoldSourceConstant(code, out var status) || !TryFoldSourceConstant(extra, out var suffix)
                || !TryResolveOrdinaryCallTarget(done, out var finish)
                || ReadFeedbackEffect(cleanup) is not { } final
                || ReadProjectedFeedback(
                    last,
                    record,
                    null,
                    false
                ) is not { } closed)
            {
                return false;
            }

            if (unary is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom shortTag }, Erlang.Pattern.Variable item]
                    }]
                }
                || ReadProjectedFeedback(
                    unary.Body,
                    record,
                    item,
                    true
                ) is not { } projected
                || stream is not
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom wideTag }, Erlang.Pattern.Variable remaining, Erlang.Pattern.Variable header]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable flag, Value: Expr.Call probe },
                        Expr.Case
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.OrElse,
                                Left: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.RecordAccess selector, Right: var check },
                                Right: Expr.Variable condition
                            }, Clauses: [var yes, var no]
                        } branch,
                        Expr.Call { Arguments: [_, _, _, _, Expr.Call length, _] } tail]
                    }
                }
                || !IsDirectStateBif(guard, AutoImportNames.IsBinary, data.Name)
                || !MatchesVariables(probe.Arguments, context) || !TryResolveOrdinaryCallTarget(probe, out var query)
                || !TryFoldSourceConstant(check, out var expected) || condition.Name != flag.Name
                || ReadPrefixedTail(
                    yes,
                    ErlangBooleanAtoms.True,
                    record,
                    header,
                    remaining
                ) is not { } positive
                || ReadPrefixedTail(
                    no,
                    ErlangBooleanAtoms.False,
                    record,
                    header,
                    remaining
                ) is not { } negative
                || !MatchesVariables(
                    tail.Arguments.Take(4).Append(tail.Arguments[^1]).ToArray(),
                    port,
                    record,
                    data,
                    limit,
                    flag
                )
                || !IsDirectStateBif(length, AutoImportNames.ByteSize, data.Name) || !HasOrdinaryClosedTryTarget(tail))
            {
                return false;
            }

            Expr.RecordAccess[] reads = [left, right, selector, closed.Field, rejected.Field, projected.Field];
            Erlang.Pattern.Variable[] bound = [record, context, port, limit];
            if (!DistinctBindings([.. bound, reason]) || !DistinctBindings([.. bound, input, data, item])
                || !DistinctBindings([.. bound, input, data, remaining, header, flag])
                || reads.Any(read => read.Name != tag.Name || read.Arity != recordTuple.Items.Count
                    || read.Value is not Expr.Variable source || source.Name != record.Name)
                || !ProvesForwardedRecord(function, 0, selector)
                || !ProvesGuardedArgument(function, 1, AutoImportNames.IsPort)
                || ReadLocalCaseResultDomain(
                    producer,
                    expired,
                    null,
                    includeReceive: true
                )
                    != (CaseResultKind.ExpectedAtom | CaseResultKind.Tuple))
            {
                return false;
            }

            int triple = Label();
            int pair = Label();
            int extended = Label();
            int alternate = Label();
            int normal = Label();
            int join = Label();
            int single = Label();
            int timeout = Label();
            int handler = Label();
            int resume = Label();
            int invalidFlag = Label();
            int invalidReply = Label();
            int invalidMessage = Label();

            EmitFrameAllocation(2, 6);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            EmitRangeProjection(0, index, 5);
            ReloadOutgoingY(5, 0);
            var at = EmitBranchCall(delay with { Module = delayModule }, location);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(list, 3);
            owner.EmitConstant(n, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(m, 1);
            at = EmitBranchCall(producer, at);
            SaveOutgoingX(0, 1);
            owner.EmitTupleArityDispatch(
                invalidMessage,
                [(2, pair), (3, triple)],
                typeFailure: timeout,
                selectorType: LocalAtomOrTupleType
            );

            Mark(triple);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitAtomTest(0, signal.Name, invalidMessage);
            EmitSavedRecordField(1, 1, 0);
            EmitPortComparison(0, 3, invalidMessage);
            var failAt = EmitFeedbackEffect(failed, at, () =>
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    5
                );
                EmitRangeTrim(4, 2);
            });
            EmitSavedRecordField(1, 2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(rejected.Producer!, failAt);
            EmitProjectedFeedback(rejected, 0, 1);

            Mark(pair);
            owner.EmitTuplePart(0, 0, 0);
            owner.Op(GetTupleElement, YRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 1);
            var nestedAt = EmitBranchCall(interpret with { Module = decoder }, at);
            SaveOutgoingX(0, 0);
            owner.EmitTupleArityDispatch(invalidReply, [(2, single), (3, extended)]);
            Mark(extended);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitAtomTest(0, wideTag.Name, invalidReply);
            owner.Op(IsBinary, LabelTag, invalidReply);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(5, 0);
            EmitFrameInitialization(5, 6);
            var probeAt = EmitBranchCall(probe with { Module = query }, nestedAt);
            EmitSavedRecordField(4, selector.Index, 1);
            EmitSavedRecordField(0, 1, 2);
            EmitSavedRecordField(0, 2, 3);
            SaveOutgoingX(0, 5);
            owner.Op(ExactEqualTest, LabelTag, normal);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(expected);
            EmitAtomMatrixSelection(0, invalidFlag, [
                (Term.A(ErlangBooleanAtoms.False), alternate), (Term.A(ErlangBooleanAtoms.True), normal)]);
            Mark(alternate);
            EmitPrefixedTail(negative, probeAt);
            JumpTo(join);
            Mark(normal);
            EmitPrefixedTail(positive, probeAt);
            Mark(join);
            EmitStateByteSize(
                length,
                1,
                0,
                4,
                YRegisterTag
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(5, 5);
            ReloadOutgoingY(3, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                null,
                [],
                []
            ), location, 6);

            Mark(single);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitAtomTest(0, shortTag.Name, invalidReply);
            EmitSavedRecordField(0, 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                4,
                YRegisterTag,
                5
            );
            EmitRangeTrim(5, 1);
            EmitBranchCall(projected.Producer!, nestedAt);
            EmitProjectedFeedback(projected, 0, 1);

            Mark(timeout);
            EmitIgnoredFeedbackCall(
                close,
                5,
                3,
                handler,
                resume,
                [1, 2, 3]
            );
            owner.EmitConstant(status, 1);
            owner.EmitConstant(suffix, 2);
            owner.MoveRegister(
                YRegisterTag,
                4,
                YRegisterTag,
                5
            );
            EmitRangeTrim(5, 1);
            ReloadOutgoingY(0, 0);
            var notifyAt = EmitBranchCall(notify with { Module = notifier }, location);
            EmitSavedRecordField(0, left.Index, 0);
            EmitSavedRecordField(0, right.Index, 1);
            var doneAt = EmitBranchCall(done with { Module = finish }, notifyAt);
            EmitFeedbackEffect(final, doneAt);
            EmitProjectedFeedback(closed, 0, 1);
            EmitBooleanCaseFailure(invalidFlag, CaseSourceLocation(branch));
            StoredFailure(invalidReply, nested, 0);
            StoredFailure(invalidMessage, outer, 1);

            return true;

            void StoredFailure(int start, Expr.Case choice, int slot)
            {
                Mark(start);
                if (CaseSourceLocation(choice) is { } source)
                {
                    owner.EmitLine(source);
                }

                owner.Op(CaseEnd, YRegisterTag, slot);
            }
        }
    }
}
