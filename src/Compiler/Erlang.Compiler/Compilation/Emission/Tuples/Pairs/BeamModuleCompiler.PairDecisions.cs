using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairDecision(
            Expr.Case Choice,
            Expr.Call Read,
            Atom Tag,
            Term Indicator,
            Expr Success,
            Erlang.Pattern.Variable First,
            Erlang.Pattern.Variable Second,
            Expr Other
        );

        private PairDecision? ReadPairDecision(Expr expression, params Erlang.Pattern.Variable[] scope)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call read, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal indicator] }], Body: var yes },
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }], Body: var no }]
                } choice
                || !DistinctBindings([.. scope, a, b]) || !TryResolveOrdinaryCallTarget(read, out _))
            {
                return null;
            }

            return new(
                choice,
                read,
                tag,
                indicator.Value,
                yes,
                a,
                b,
                no
            );
        }

        private static bool ForwardsPair(PairDecision plan, Expr result) =>
            result is Expr.Tuple tuple && MatchesVariables(tuple.Items, plan.First, plan.Second);

        private void EmitDecisionTests(PairDecision plan, int alternative)
        {
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.Tag.Name, alternative);
            owner.EmitTuplePart(0, 1, 1);
            EmitDecisionIndicator(1, plan.Indicator, alternative);
        }

        private void EmitDecisionIndicator(int register, Term value, int alternative)
        {
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, register);
            owner.LiteralOperand(value);
        }

        private void EmitEmptyNoticeArguments(DictionaryNotice notice)
        {
            owner.EmitDictionaryLookup(0, notice.Key);
            owner.EmitConstant(notice.Format, 3);
            owner.EmitConstant(notice.Subject, 2);
            owner.EmitConstant(Nil.Value, 4);
            owner.EmitConstant(notice.Level, 1);
        }

        private void EmitProjectedNoticeArguments(DictionaryNotice notice, int? leading)
        {
            EmitOwnedRecordHeap((leading.HasValue ? 3 : 2) * ConsHeapWords, 2);
            owner.EmitDictionaryLookup(2, notice.Key);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, leading.HasValue ? 0 : 4);
            if (leading.HasValue)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, leading.Value), 0, 4);
            }

            owner.EmitConstant(notice.Level, 1);
            owner.EmitConstant(notice.Format, 3);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(notice.Subject, 2);
        }

        private BeamSourceLocation EmitPairedNotice(DictionaryNotice notice)
        {
            EmitFrameAllocation(2, 2, notice.Arguments.Length * ConsHeapWords);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);

            return EmitShortNotice(notice, 1, location);
        }

        private bool TryEmitPairDecisions(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }
            if (function.Arity == 1 && function.Clauses.Count >= 2)
            {
                return TryEmitNoticeListDispatch(function, failure);
            }
            if (function.Clauses is [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: null,
                    Body: Expr.Sequence { Items: [var message, var result] }
                }]
                && ReadNoticeArguments(message, input.Name) is { } entry && ReadPairDecision(result, input) is { Success: Expr.Call finish } test
                && MatchesVariables(test.Read.Arguments, input) && MatchesVariables(finish.Arguments, input)
                && TryResolveOrdinaryCallTarget(finish, out _) && ForwardsPair(test, test.Other))
            {
                int fail = Label();
                int unknown = Label();
                EmitFrameAllocation(1, 1, ConsHeapWords);
                SaveOutgoingX(0, 0);
                var at = EmitShortNotice(entry, 0, location);
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(test.Read, at);
                EmitTupleArityGuard(0, 2, unknown);
                EmitDecisionTests(test, fail);
                ReloadOutgoingY(0, 0);
                EmitBranchTail(finish, 1, at);
                Mark(fail);
                owner.EmitFrameReturn(1);
                Mark(unknown);
                EmitCaseEnd(CaseSourceLocation(test.Choice));

                return true;
            }

            if (function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: var body }])
            {
                return false;
            }

            var decision = body is Expr.Sequence { Items: [_, var last] } ? last : body;
            if (ReadPairDecision(decision, a, b) is not { } plan || !MatchesVariables(plan.Read.Arguments, a)
                || plan.Other is not Expr.Sequence { Items: [.., Expr.Call cleanup, var returned] } other
                || !MatchesVariables(cleanup.Arguments, b) || !TryResolveOrdinaryCallTarget(cleanup, out _) || !ForwardsPair(plan, returned))
            {
                return false;
            }

            if (body is Expr.Sequence { Items: [var report, _] } && ReadNoticeArguments(report, a.Name, b.Name) is { } before
                && plan.Success is Expr.Sequence { Items: [var ok, Expr.Call { Module: null, DynamicRemote: false } commit] }
                && ReadNoticeArguments(ok) is { } accepted && MatchesVariables(commit.Arguments, b)
                && entries.TryGetValue((commit.Function, 1), out int target) && other.Items.Count == 3
                && ReadNoticeArguments(other.Items[0], plan.First.Name, plan.Second.Name) is { } rejected)
            {
                int fail = Label();
                int unknown = Label();
                var at = EmitPairedNotice(before);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([1]);
                at = EmitBranchCall(plan.Read, at);
                SaveOutgoingX(0, 1);
                EmitTupleArityGuard(0, 2, unknown);
                owner.EmitTuplePart(0, 0, 0);
                EmitSavedTuplePart(
                    1,
                    1,
                    XRegisterTag,
                    1
                );
                owner.EmitAtomTest(0, plan.Tag.Name, fail);
                EmitDecisionIndicator(1, plan.Indicator, fail);
                EmitEmptyNoticeArguments(accepted);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                EmitBranchCall(accepted.Call, at);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(owner.LocalCallTarget(commit.Function, 1, target), 1, 1);
                Mark(fail);
                EmitProjectedNoticeArguments(rejected, null);
                at = EmitBranchCall(rejected.Call, at);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                EmitBranchCall(cleanup, at);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                Mark(unknown);
                EmitCaseEnd(CaseSourceLocation(plan.Choice));

                return true;
            }

            if (body is Expr.Case && plan.Success is Expr.Call { Module: null, DynamicRemote: false } advance && other.Items.Count == 2
                && MatchesVariables(advance.Arguments, b) && entries.TryGetValue((advance.Function, 1), out int continuation))
            {
                int fail = Label();
                int unknown = Label();
                EmitFrameAllocation(2, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 1);
                var at = EmitBranchCall(plan.Read, location);
                SaveOutgoingX(0, 0);
                EmitTupleArityGuard(0, 2, unknown);
                owner.EmitTuplePart(0, 0, 0);
                owner.EmitAtomTest(0, plan.Tag.Name, fail);
                EmitSavedTuplePart(
                    0,
                    1,
                    XRegisterTag,
                    0
                );
                EmitDecisionIndicator(0, plan.Indicator, fail);
                ReloadOutgoingY(1, 0);
                EmitTailLocal(owner.LocalCallTarget(advance.Function, 1, continuation), 1, 2);
                Mark(fail);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                EmitBranchCall(cleanup, at);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                Mark(unknown);
                EmitCaseEnd(CaseSourceLocation(plan.Choice));

                return true;
            }

            return false;
        }

        private sealed record NoticedListArm(
            DictionaryNotice Notice,
            Expr.Match Match,
            Expr.Call Read,
            Expr.Call Tail,
            int Entry
        );

        private bool TryEmitNoticeListDispatch(FunctionDefinition function, int failure)
        {
            var branches = new SortedDictionary<Atom, NoticedListArm>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom key },
                        .., Erlang.Pattern.Variable arg], Tail: null
                        } list],
                        Body: Expr.Sequence
                        {
                            Items: [var message, Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }, Value: Expr.Call read
                            } match,
                        Expr.Call { Module: null, DynamicRemote: false } tail]
                        }
                    }
                    || list.Items.Count is < 2 or > 3 || !DistinctBindings(a, b, arg)
                    || !IndependentVariables(list.Items.Skip(1), a, b) || list.Items.Skip(1).Any(IsWildcard)
                    || !MatchesVariables(read.Arguments, arg) || !TryResolveOrdinaryCallTarget(read, out _)
                    || !MatchesVariables(tail.Arguments, [.. list.Items.Skip(1).SkipLast(1).Cast<Erlang.Pattern.Variable>(), a, b])
                    || !entries.TryGetValue((tail.Function, tail.Arguments.Count), out int entry)
                    || ReadNoticeArguments(message) is not { } notice || !branches.TryAdd(key, new(
                        notice,
                        match,
                        read,
                        tail,
                        entry
                    )))
                {
                    return false;
                }
            }

            var arms = branches.Reverse().Select(pair => (pair.Key, Plan: pair.Value, Start: Label())).ToArray();
            var failures = arms.Select(_ => Label()).ToArray();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitAtomMatrixSelection(1, failure, arms.Reverse().Select(row => (row.Key, row.Start)));
            for (int i = 0; i < arms.Length; i++)
            {
                var arm = arms[i].Plan;
                int arity = arm.Tail.Arguments.Count;
                Mark(arms[i].Start);
                owner.EmitNonemptyList(2, failure);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                if (arity == 3)
                {
                    owner.EmitNonemptyList(2, failure);
                    owner.EmitListParts(
                        2,
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        2
                    );
                }

                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                EmitFrameAllocation(arity == 3 ? 4 : 2, arity - 1);
                if (arity == 3)
                {
                    SaveOutgoingX(3, 0);
                }

                SaveOutgoingX(1, arity - 2);
                EmitEmptyNoticeArguments(arm.Notice);
                var at = EmitBranchCall(arm.Notice.Call, location);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, arity - 2);
                EmitBranchCall(arm.Read, at);
                EmitTupleArityGuard(0, 2, failures[i]);
                owner.EmitTuplePart(0, 0, 1);
                if (arity == 3)
                {
                    owner.EmitTuplePart(0, 1, 2);
                    ReloadOutgoingY(0, 0);
                }
                else
                {
                    owner.EmitTuplePart(0, 1, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }

                EmitTailLocal(owner.LocalCallTarget(arm.Tail.Function, arity, arm.Entry), arity, arity - 2);
            }

            for (int i = 0; i < arms.Length; i++)
            {
                EmitTupleFormatFailure(failures[i], arms[i].Plan.Match, 0);
            }

            return true;
        }
    }
}
