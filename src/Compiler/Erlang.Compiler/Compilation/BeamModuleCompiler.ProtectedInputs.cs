using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedInputs(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [{ Guard: null, Body: Expr.Try block } clause]
                || !IsWholeTry(block) || !HasUnconditionalParameters(clause) || clause.Patterns.Any(IsWildcard))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var handler = block.Catches[0].Body;
            if (inputs is [var input] && block.Body is Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: var ignored, Value: Expr.Call test }, Expr.Literal success]
                } && IsWildcard(ignored) && MatchesVariables(test.Arguments, input)
                && TryResolveOrdinaryCallTarget(test, out _) && handler is Expr.Literal rejected)
            {
                int failed = Label();
                EmitFrameAllocation(1, 1);
                owner.Op(TryEnter, YRegisterTag, 0);
                owner.Operand(LabelTag, failed);
                EmitBranchCall(test, location);
                owner.Op(TryEnd, YRegisterTag, 0);
                owner.EmitConstant(success.Value, 0);
                owner.EmitFrameReturn(1);
                Mark(failed);
                owner.Op(TryCase, YRegisterTag, 0);
                owner.EmitConstant(rejected.Value, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (handler is not Expr.Call { Arguments: [Expr.Literal reason, Expr.List { Tail: null } args] } fail
                || !MatchesVariables(args.Items, inputs) || !TryResolveOrdinaryCallTarget(fail, out _, allowControlTransfer: true)
                || block.Body is Expr.Call call && !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            // The exceptional continuation owns the original inputs. Only
            // the intermediate result can die before the final protected call.
            int width;
            Action emit;
            if (inputs is [var source] && block.Body is Expr.Case decision && TryEmitProtectedLists(decision, source, out var branch))
            {
                width = 2;
                emit = branch;
            }
            else if (inputs is [var a, var b] && block.Body is Expr.Call { Arguments: [Expr.Call left, Expr.Call right] } apply
                && MatchesVariables(left.Arguments, a) && MatchesVariables(right.Arguments, b)
                && TryResolveOrdinaryCallTarget(left, out _) && TryResolveOrdinaryCallTarget(right, out _))
            {
                width = 4;
                emit = () =>
                {
                    var at = EmitBranchCall(left, location);
                    SaveOutgoingX(0, 0);
                    ReloadOutgoingY(1, 0);
                    at = EmitBranchCall(right, at);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    owner.EmitSlotKills([0]);
                    EmitBranchCall(apply, at);
                };
            }
            else if (inputs is [var item] && block.Body is Expr.Call { Arguments: [Expr.Variable first, Expr.Literal suffix] } unary && first.Name == item.Name)
            {
                width = 2;
                emit = () =>
                {
                    owner.EmitConstant(suffix.Value, 1);
                    EmitBranchCall(unary, location);
                };
            }
            else
            {
                return false;
            }

            int exception = Label();
            int token = width - 1;
            EmitFrameAllocation(inputs.Length, width);
            if (token > inputs.Length)
            {
                EmitFrameInitialization(0, token - inputs.Length);
            }
            for (int i = inputs.Length - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, token - 1 - i);
            }

            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, exception);
            emit();
            EmitNormalTryReturn(token, width, exception);
            EmitOwnedRecordHeap(ConsHeapWords * inputs.Length, 0);
            for (int i = inputs.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, token - 1 - i), i + 1 == inputs.Length ? null : 0, i == 0 ? 1 : 0);
            }

            owner.EmitConstant(reason.Value, 0);
            EmitBranchTail(fail, width, location);

            return true;
        }
    }
}
