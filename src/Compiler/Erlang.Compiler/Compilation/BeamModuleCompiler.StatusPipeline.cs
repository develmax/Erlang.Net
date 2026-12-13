using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StatusPipeline(
            DictionaryNotice Notice,
            PairDecision Initial,
            Expr.Case Collect,
            Expr.Call Dispatch,
            Term Success,
            Term Indicator,
            PairDecision Recover
        );

        private bool IsLocalStatusPair(Expr.Call call)
        {
            if (call is not { Module: null, DynamicRemote: false, Arguments.Count: 2 } || owner.IsDeclaredNative((call.Function, 2))
                || !localFunctions.TryGetValue((call.Function, 2), out var target)
                || target.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: var body }]
                || ReadPairDecision(body, a, b) is not { Success: Expr.Call { Module: null, DynamicRemote: false } next } plan
                || !MatchesVariables(plan.Read.Arguments, a) || !MatchesVariables(next.Arguments, b)
                || plan.Other is not Expr.Sequence { Items: [Expr.Call cleanup, var answer] }
                || !MatchesVariables(cleanup.Arguments, b) || !ForwardsPair(plan, answer)
                || owner.IsDeclaredNative((next.Function, 1)) || !localFunctions.TryGetValue((next.Function, 1), out var loop))
            {
                return false;
            }

            return ReadProtectedIteration(loop) is { Final: TupleTerm { Items.Count: 2 }, Failure: TupleTerm { Items.Count: 2 } };
        }

        private StatusPipeline? ReadStatusPipeline(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence { Items: [var message, var body] }
                }]
                || ReadNoticeArguments(message, a.Name, b.Name) is not { } notice
                || ReadPairDecision(body, a, b) is not
                {
                    Success: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable input, var seed]
                        } dispatch, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Literal { Value: Integer marker }]
                            }], Body: var constant
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                                }, Erlang.Pattern.Variable done]
                            }], Body: var retry
                        }]
                    } decision
                } initial
                || !MatchesVariables(initial.Read.Arguments, a) || !ForwardsPair(initial, initial.Other) || input.Name != b.Name
                || !IsNilExpression(seed) || !AttributeLiteral.TryNormalizeConstant(constant, out var success)
                || !marker.Value.IsZero || owner.IsDeclaredNative((dispatch.Function, 2))
                || !localFunctions.TryGetValue((dispatch.Function, 2), out var loop)
                || ReadProtectedIteration(loop) is not
                {
                    Final: TupleTerm { Items: [Atom end, var final] },
                    Failure: TupleTerm { Items.Count: 2 }
                } iteration
                || !tag.Equals(end) || !marker.Equals(final)
                || !HasOnlyLocalCalls(loop, 2, (caller, site) => caller == loop
                    ? ReferenceEquals(site, iteration.Loop) : IsNilExpression(site.Arguments[1]))
                || ReadPairDecision(
                    retry,
                    a,
                    b,
                    first,
                    second,
                    done
                ) is not { Success: Expr.Tuple recovered } recover
                || !MatchesVariables(recover.Read.Arguments, a, done) || !MatchesVariables(recovered.Items, first, second)
                || !ForwardsPair(recover, recover.Other) || !IsLocalStatusPair(recover.Read))
            {
                return null;
            }

            return new(
                notice,
                initial,
                decision,
                dispatch,
                success,
                marker,
                recover
            );
        }

        private bool TryEmitStatusPipeline(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !CanUseEntryTypeFacts() || function.Arity != 2)
            {
                return false;
            }
            if (ReadStatusPipeline(function) is not { } plan)
            {
                return TryEmitValidatedStatus(function);
            }

            int complete = Label();
            int leave = Label();
            int unmatched = Label();
            int invalid = Label();
            var at = EmitPairedNotice(plan.Notice);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(plan.Initial.Read, at);
            EmitTupleArityGuard(0, 2, invalid);
            EmitDecisionTests(plan.Initial, leave);
            owner.EmitConstant(Nil.Value, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(plan.Dispatch, at);
            SaveRequestField(0, 0, 0);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsTuple, LabelTag, complete);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits, registerTag: YRegisterTag);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            EmitBranchCall(plan.Recover.Read, at);
            EmitDecisionTests(plan.Recover, leave);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            Mark(complete);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.EmitTypedRegister(
                1,
                ProperListTypeBits | IntegerTypeBits,
                0,
                0
            );
            owner.LiteralOperand(plan.Indicator);
            owner.EmitConstant(plan.Success, 0);
            owner.EmitFrameReturn(2);
            Mark(leave);
            owner.EmitFrameReturn(2);
            Mark(unmatched);
            EmitCaseEnd(CaseSourceLocation(plan.Collect));
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(plan.Initial.Choice));

            return true;
        }

        private bool TryEmitValidatedStatus(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence
                    {
                        Items: [var report, Expr.Case
                        {
                            Value: Expr.Call check, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }], Body: Expr.Sequence
                                {
                                    Items: [
                        Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] },
                                        Value: Expr.Call prepare
                                    } match, var body]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable index] }],
                                Body: Expr.Tuple { Items: [Expr.Literal result, Expr.Variable arg] }
                            }]
                        } decision]
                    }
                }]
                || !DistinctBindings(
                    a,
                    b,
                    x,
                    y
                ) || !DistinctBindings(a, b, index) || arg.Name != index.Name
                || ReadNoticeArguments(report, a.Name) is not { } notice || !MatchesVariables(check.Arguments, b, a)
                || !TryResolveOrdinaryCallTarget(check, out _) || !MatchesVariables(prepare.Arguments, b)
                || !TryResolveOrdinaryCallTarget(prepare, out _)
                || ReadPairDecision(
                    body,
                    a,
                    b,
                    x,
                    y
                ) is not
                {
                    Read: { Module: null, DynamicRemote: false } run,
                    Success: Expr.Call { Module: null, DynamicRemote: false } commit
                } plan
                || !MatchesVariables(run.Arguments, x, y) || !MatchesVariables(commit.Arguments, x, y)
                || !entries.TryGetValue((commit.Function, 2), out int next) || !ForwardsPair(plan, plan.Other)
                || owner.IsDeclaredNative((run.Function, 2)) || !localFunctions.TryGetValue((run.Function, 2), out var producer)
                || ReadStatusPipeline(producer) is not { Success: TupleTerm { Items.Count: 2 } })
            {
                return false;
            }

            int atom = Label();
            int leave = Label();
            int bad = Label();
            int invalid = Label();
            var at = EmitPairedNotice(notice);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(check, at);
            EmitCheckedPairSelector(failure, atom, invalid);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitCallbackPair(result.Value);
            owner.EmitFrameReturn(2);
            Mark(atom);
            owner.EmitAtomTest(0, accepted.Name, invalid);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(prepare, at);
            EmitTupleArityGuard(0, 2, bad);
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(run, at);
            EmitDecisionTests(plan, leave);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(commit.Function, 2, next), 2, 2);
            Mark(leave);
            owner.EmitFrameReturn(2);
            EmitTupleFormatFailure(bad, match, 0);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }
    }
}
