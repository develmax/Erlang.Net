using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Save the first checked product as one term. Delay projection
        // until both calls have returned and the list heap is available.
        private bool TryEmitJoinedTupleList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Tuple left, Value: Expr.Call { Arguments.Count: 0 } first } a,
                    Expr.Match { Pattern: Erlang.Pattern.Tuple right, Value: Expr.Call { Arguments.Count: 0 } second } b,
                    Expr.Call { Arguments: [Expr.Literal format, Expr.List { Tail: null, Items: var items }] } tail
                ]
                    }
                }
            ] || !IndependentVariables(left.Items.Concat(right.Items)) || !TryResolveOrdinaryCallTarget(tail, out _)
                || !IsTotal(first) || !IsTotal(second))
            {
                return false;
            }

            var fields = left.Items.Concat(right.Items).Cast<Erlang.Pattern.Variable>().ToArray();
            int prefix = items.Count - fields.Length;
            if (fields.Length < 2 || fields.Length >= FirstReservedXRegister || right.Items.Count == 0 || fields.Any(IsWildcard)
                || prefix < 1 || items.Take(prefix).Any(item => item is not Expr.Literal)
                || !MatchesVariables(items.Skip(prefix).ToArray(), fields))
            {
                return false;
            }

            int failFirst = Label();
            int failSecond = Label();
            EmitFrameAllocation(0, 1);
            owner.InitStackSlot(0);
            Call(first.Module, first.Function, 0);
            SaveOutgoingX(0, 0);
            owner.EmitTupleCheck(0, left.Items.Count, failFirst);
            Call(second.Module, second.Function, 0);
            owner.EmitTupleCheck(0, right.Items.Count, failSecond);
            EmitOwnedRecordHeap(items.Count * ConsHeapWords, 1);
            for (int i = 0; i < fields.Length; i++)
            {
                bool saved = i < left.Items.Count;
                owner.EmitTuplePart(
                    0,
                    saved ? i : i - left.Items.Count,
                    (i + 1) % fields.Length,
                    saved ? YRegisterTag : XRegisterTag
                );
            }

            for (int i = fields.Length - 1; i >= 0; i--)
            {
                EmitFormatCons(
                    XRegisterTag,
                    (i + 1) % fields.Length,
                    i == fields.Length - 1 ? null : XRegisterTag,
                    0,
                    0
                );
            }

            for (int i = prefix - 1; i >= 0; i--)
            {
                var item = (Expr.Literal)items[i];
                EmitBranchCons(() => owner.LiteralOperand(item.Value), 0, i == 0 ? 1 : 0);
            }

            owner.EmitConstant(format.Value, 0);
            EmitBranchTail(tail, 1, location);
            EmitColumnMatchFailure(
                failSecond,
                b,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                failFirst,
                a,
                XRegisterTag,
                0
            );

            return true;

            bool IsTotal(Expr.Call call) => call.Function is AutoImportNames.Date or AutoImportNames.Time
                && owner.ResolvesErlangBif(call);
        }
    }
}
