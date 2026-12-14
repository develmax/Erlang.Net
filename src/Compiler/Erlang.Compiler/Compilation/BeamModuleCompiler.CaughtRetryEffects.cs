using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetryEffect(ContextualEffect Notice, Expr.Call Report, Term Descriptor);

        private RetryEffect? ReadRetryEffect(
            Expr notice,
            Expr report,
            Erlang.Pattern.Variable category,
            Erlang.Pattern.Variable? detail
        )
        {
            Erlang.Pattern.Variable[] values = detail is null ? [category] : [category, detail, detail];
            if (ReadContextualEffect(notice, detail is null ? [category] : [category, detail]) is not { } effect
                || report is not Expr.Call { Arguments: [var message, Expr.List { Tail: null } items] } log
                || !MatchesVariables(items.Items, values) || !TryFoldSourceConstant(message, out var text)
                || !TryResolveOrdinaryCallTarget(log, out _))
                return null;

            return new(effect, log, text);
        }

        private bool TryEmitCaughtRetryEffects(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Variable first, AliasPattern alias, Erlang.Pattern.Variable last],
                        Body: Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call attempt }, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom outer },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, Erlang.Pattern.Variable id] }]
                                }],
                                Body: Expr.Case { Value: Expr.Call probe } choice
                            },
                            { Guard: null, Patterns: [var wildcard], Body: var result }]
                        }
                    }]
                || !TryReadPatternAlias(alias, out var source, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable unused] }
                || !DistinctBindings(
                    first,
                    last,
                    source,
                    key,
                    id
                ) || !IndependentVariables(
                    [unused],
                    first,
                    last,
                    source,
                    key,
                    id
                )
                || !MatchesVariables(
                    attempt.Arguments,
                    source,
                    first,
                    last
                ) || !MatchesVariables(probe.Arguments, source, id)
                || !IsWildcard(wildcard) || !TryFoldSourceConstant(result, out var empty)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Sequence { Items: [var notice, var record, Expr.Call repeat] }
                || no is not Expr.Sequence { Items: [var stop, var error] }
                || !MatchesVariables(
                    repeat.Arguments,
                    first,
                    source,
                    last
                )
                || !new[] { attempt, probe, repeat }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || ReadRetryEffect(
                    notice,
                    record,
                    key,
                    id
                ) is not { } retry
                || ReadRetryEffect(
                    stop,
                    error,
                    key,
                    null
                ) is not { } abort)
                return false;

            int caught = Label();
            int again = Label();
            int final = Label();
            int done = Label();
            int invalid = Label();
            EmitTupleArityGuard(1, 2, failure);
            EmitFrameAllocation(3, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            EnterCatch(4, caught);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(attempt, location);
            EndCatch(4, caught);
            EmitDetailRecordTest(
                0,
                2,
                outer,
                done
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                2,
                inner,
                done
            );
            SaveRequestField(0, 1, 4);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(probe, at);
            owner.Op(GetTupleElement, YRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitBooleanSelector(again, final, invalid);
            EmitOwnedRecordHeap(retry.Notice.Words, 0);
            PrepareContextualEffect(retry.Notice, (YRegisterTag, 0), (YRegisterTag, 4));
            var previous = EmitBranchCall(retry.Notice.Call, at);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 0);
            EmitWindowSingleton(YRegisterTag, 4, 0);
            EmitDigitCons(YRegisterTag, 4);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            EmitRangeTrim(2, 3);
            owner.EmitConstant(retry.Descriptor, 0);
            previous = EmitBranchCall(retry.Report, previous);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(repeat, 3, previous);

            Mark(final);
            EmitOwnedRecordHeap(abort.Notice.Words, 0);
            PrepareContextualEffect(abort.Notice, (YRegisterTag, 0));
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 1);
            at = EmitBranchCall(abort.Notice.Call, at);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitWindowSingleton(YRegisterTag, 0, 1);
            owner.EmitConstant(abort.Descriptor, 0);
            EmitProtectedProjectionTail(abort.Report, 1, at);
            Mark(done);
            owner.EmitConstant(empty, 0);
            owner.EmitFrameReturn(5);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;
        }
    }
}
