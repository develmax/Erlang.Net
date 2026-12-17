using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ReportedReply(
            DictionaryNotice Success,
            DictionaryNotice Failure,
            DictionaryNotice Done,
            Expr.Call Recover,
            Expr.Call Cleanup
        );

        private sealed record ProtectedIteration(
            Expr.Match Match,
            Expr.Call Read,
            Expr.Case Choice,
            Expr.Call Attempt,
            Term[] Prefix,
            Atom Tag,
            Term Indicator,
            Atom Caught,
            Expr.Call Warn,
            Term Text,
            Term Failure,
            Term Final,
            Expr.Call Loop,
            ReportedReply? Reports
        );

        private ProtectedIteration? ReadProtectedIteration(FunctionDefinition function)
        {
            if (function.Arity is not 1 and not 2 || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable id, Erlang.Pattern.Variable data] }],
                        Tail: Erlang.Pattern.Variable rest
                    }, ..], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable values] }, Value: Expr.Call read } match,
                    Expr.Case
                        {
                            Value: Expr.Catch
                            {
                                Operand: Expr.Call
                                {
                                    Arguments: [Expr.Variable target, Expr.List
                                    {
                                        Items: [
                        .., Expr.Variable input], Tail: null
                                    } request]
                                } attempt
                            }, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal indicator]
                                }], Body: var success
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom caught }, Erlang.Pattern.Variable reason]
                                }], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Call { Arguments: [var literal, Expr.List { Tail: null } errorArgs] } warn, .., var failed]
                                } error
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Variable code, Erlang.Pattern.Variable index]
                                }], Body: var other
                            }]
                        } choice]
                    }
                } start,
                { Guard: null, Patterns: [var nil, ..], Body: var final } stop]
                || !IsEmptyListPattern(nil) || tag.Equals(caught) || !MatchesVariables(read.Arguments, data)
                || id.Name != target.Name || input.Name != values.Name || !MatchesVariables(errorArgs.Items, reason)
                || !AttributeLiteral.TryNormalizeConstant(literal, out var text)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(attempt, out _)
                || !TryResolveOrdinaryCallTarget(warn, out _))
            {
                return null;
            }

            var prefix = new Term[request.Items.Count - 1];
            for (int i = 0; i < prefix.Length; i++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(request.Items[i], out var value))
                {
                    return null;
                }

                prefix[i] = value;
            }

            Erlang.Pattern.Variable[] bound = [id, data, rest, values];
            if (function.Arity == 2)
            {
                if (start.Patterns[1] is not Erlang.Pattern.Variable done || stop.Patterns[1] is not Erlang.Pattern.Variable
                    || success is not Expr.Call
                    {
                        Arguments: [Expr.Variable tail, Expr.List
                        {
                            Items: [
                        Expr.Tuple original], Tail: Expr.Variable previous
                        }]
                    }
                    || rest.Name != tail.Name || !MatchesVariables(original.Items, id, data) || previous.Name != done.Name
                    || failed is not Expr.Tuple { Items: [var exception, Expr.Variable kept] } || kept.Name != done.Name
                    || other is not Expr.Tuple { Items: [var returned, Expr.Variable same] } || same.Name != done.Name)
                {
                    return null;
                }

                bound = [.. bound, done];
                failed = exception;
                other = returned;
            }

            if (!DistinctBindings([.. bound, code, index]) || !DistinctBindings([.. bound, reason])
                || !IndependentVariables([unused], [.. bound, code, index]) || !IndependentVariables([unused], [.. bound, reason]))
            {
                return null;
            }

            ReportedReply? reports = null;
            if (function.Arity == 1 && success is Expr.Sequence { Items: [var status, var proceed] })
            {
                if (error.Items is not [_, Expr.Call recover, _] || other is not Expr.Sequence { Items: [var message, Expr.Call cleanup, var pair] }
                    || final is not Expr.Sequence { Items: [var done, var end] } || !MatchesVariables(recover.Arguments, rest)
                    || !MatchesVariables(cleanup.Arguments, rest) || !TryResolveOrdinaryCallTarget(recover, out _)
                    || !TryResolveOrdinaryCallTarget(cleanup, out _) || ReadNoticeArguments(status, id.Name) is not { } positive
                    || ReadNoticeArguments(
                        message,
                        id.Name,
                        code.Name,
                        index.Name
                    ) is not { } negative
                    || ReadNoticeArguments(done) is not { } empty)
                {
                    return null;
                }

                reports = new(
                    positive,
                    negative,
                    empty,
                    recover,
                    cleanup
                );
                success = proceed;
                other = pair;
                final = end;
            }
            else if (error.Items.Count != 2)
            {
                return null;
            }

            if (success is not Expr.Call { Module: null, DynamicRemote: false } loop || loop.Function != function.Name
                || function.Arity == 1 && !MatchesVariables(loop.Arguments, rest) || other is not Expr.Tuple tuple
                || !MatchesVariables(tuple.Items, code, index) || !AttributeLiteral.TryNormalizeConstant(failed, out var fail)
                || !AttributeLiteral.TryNormalizeConstant(final, out var finish))
            {
                return null;
            }

            return new(
                match,
                read,
                choice,
                attempt,
                prefix,
                tag,
                indicator.Value,
                caught,
                warn,
                text,
                fail,
                finish,
                loop,
                reports
            );
        }

        private bool TryEmitProtectedIteration(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || ReadProtectedIteration(function) is not { } plan || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int handler = Label();
            int proceed = Label();
            int failed = Label();
            int other = Label();
            int end = Label();
            int bad = Label();
            int unmatched = Label();
            int width = function.Arity;
            int size = width + 2;
            int token = size - 1;
            bool accumulate = width == 2;
            int first = plan.Reports is null ? 1 : 0;
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                width,
                XRegisterTag,
                width + 1
            );
            EmitTupleArityGuard(width, 2, failure);
            EmitFrameAllocation(size, size);
            owner.EmitSlotKills([token]);
            if (accumulate)
            {
                SaveOutgoingX(2, 0);
                SaveOutgoingX(3, 1);
                SaveOutgoingX(1, 2);
            }
            else
            {
                SaveOutgoingX(2, 1);
                SaveRequestField(1, 0, 0);
            }

            owner.EmitTuplePart(width, 1, 0);
            var at = EmitBranchCall(plan.Read, location);
            EmitTupleArityGuard(0, 2, unmatched);
            EmitOwnedRecordHeap((plan.Prefix.Length + 1) * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, plan.Prefix.Length == 0 ? 1 : 0);
            for (int i = plan.Prefix.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(plan.Prefix[i]), 0, i == 0 ? 1 : 0);
            }

            EnterCatch(token, handler);
            if (accumulate)
            {
                EmitSavedTuplePart(
                    0,
                    0,
                    XRegisterTag,
                    0
                );
            }
            else
            {
                ReloadOutgoingY(0, 0);
                if (plan.Reports is null)
                {
                    owner.EmitSlotKills([0]);
                }
            }

            at = EmitBranchCall(plan.Attempt, at);
            EndCatch(token, handler);
            if (plan.Reports is null)
            {
                EmitTupleArityGuard(0, 2, bad);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
            }
            else
            {
                SaveOutgoingX(0, token);
                owner.Op(IsTuple, LabelTag, bad);
                owner.Operand(YRegisterTag, token);
                owner.Op(TestArity, LabelTag, bad);
                owner.Operand(YRegisterTag, token);
                owner.Operand(BeamWire.UnsignedTag, 2);
                EmitSavedTuplePart(
                    token,
                    0,
                    XRegisterTag,
                    0
                );
                EmitSavedTuplePart(
                    token,
                    1,
                    XRegisterTag,
                    1
                );
            }

            EmitAtomMatrixSelection(first, other, new[] { (plan.Caught, failed), (plan.Tag, proceed) }
                .OrderBy(row => row.Item1, Comparer<Atom>.Create(CompareAtoms)));
            Mark(proceed);
            EmitDecisionIndicator(first + 1, plan.Indicator, other);
            if (plan.Reports is { } reports)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.EmitDictionaryLookup(0, reports.Success.Key);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 4);
                owner.EmitConstant(reports.Success.Subject, 2);
                owner.EmitConstant(reports.Success.Format, 3);
                owner.EmitConstant(reports.Success.Level, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 1);
                EmitBranchCall(reports.Success.Call, at);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, 1);
            }
            else
            {
                if (accumulate)
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 0);
                    owner.Op(PutList, YRegisterTag, 0);
                    owner.Operand(YRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                }

                ReloadOutgoingY(1, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, width, entry), width, size);
            }

            Mark(failed);
            EmitOwnedRecordHeap(ConsHeapWords, first + 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, first + 1), null, 1);
            bool retained = accumulate || plan.Reports is not null;
            if (retained)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    token - 1,
                    YRegisterTag,
                    token
                );
            }

            EmitRangeTrim(retained ? token : size, retained ? 1 : 0);
            owner.EmitConstant(plan.Text, 0);
            var reported = EmitBranchCall(plan.Warn, at);
            if (accumulate)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(plan.Failure);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
            else
            {
                if (plan.Reports is not null)
                {
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 0);
                    EmitBranchCall(plan.Reports.Recover, reported);
                }

                owner.EmitConstant(plan.Failure, 0);
                owner.EmitFrameReturn();
            }

            Mark(other);
            if (plan.Reports is not null)
            {
                EmitProjectedNoticeArguments(plan.Reports.Failure, 0);
                EmitRangeTrim(1, 2);
                var previous = EmitBranchCall(plan.Reports.Failure.Call, at);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                EmitBranchCall(plan.Reports.Cleanup, previous);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }
            else
            {
                if (accumulate)
                {
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 2);
                }

                owner.EmitFrameReturn(size);
            }

            Mark(end);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            if (plan.Reports is not null)
            {
                EmitFrameAllocation(0, 0);
                EmitEmptyNoticeArguments(plan.Reports.Done);
                EmitBranchCall(plan.Reports.Done.Call, location);
                owner.EmitConstant(plan.Final, 0);
                owner.EmitFrameReturn();
            }
            else
            {
                owner.EmitConstant(plan.Final, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }

            Mark(bad);
            if (CaseSourceLocation(plan.Choice) is { } source)
            {
                owner.EmitLine(source);
            }

            owner.Op(CaseEnd, plan.Reports is null ? XRegisterTag : YRegisterTag, plan.Reports is null ? 0 : token);
            EmitTupleFormatFailure(unmatched, plan.Match, 0);

            return true;
        }
    }
}
