using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMappedPairProduct(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom source },
                        var item, Erlang.Pattern.Variable trailing]
                        }, Erlang.Pattern.Variable context], Body: var body
                    }]
                || !DistinctBindings(trailing, context))
            {
                return false;
            }

            if (item is Erlang.Pattern.List { Tail: null, Items.Count: >= 2 } list
                && ReadProviderTuple(body) is
                {
                    Items: [Expr.Literal { Value: Atom resultTag },
                    Expr.List { Tail: null } updated, Expr.Call final]
                }
                && list.Items.Count == updated.Items.Count && list.Items.Count + 4 < FirstReservedXRegister
                && IndependentVariables(list.Items, trailing, context)
                && MatchesVariables(final.Arguments, trailing, context) && HasOrdinaryClosedTryTarget(final))
            {
                int count = updated.Items.Count;
                var calls = new List<Expr.Call>();
                for (int i = 0; i < count; i++)
                {
                    if (list.Items[i] is not Erlang.Pattern.Variable head || IsWildcard(head)
                        || updated.Items[i] is not Expr.Call operation || !HasOrdinaryClosedTryTarget(operation)
                        || !MatchesVariables(operation.Arguments, head, context))
                    {
                        return false;
                    }
                    calls.Add(operation);
                }

                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    source,
                    3
                );
                owner.EmitTuplePart(0, 1, 2);
                // This projection belongs to the live prefix across every list test.
                owner.frameEntryTupleReads.Add((entries[(function.Name, function.Arity)], 0, 2, 3));
                owner.EmitTuplePart(0, 2, 3);
                for (int i = 0; i < count; i++)
                {
                    owner.EmitNonemptyList(2, failure);
                    owner.EmitListParts(
                        2,
                        XRegisterTag,
                        4 + i,
                        XRegisterTag,
                        2
                    );
                }
                owner.EmitNilTest(XRegisterTag, 2, failure);
                EmitFrameAllocation(4 + count, count + 1);
                for (int i = 1; i < count; i++)
                {
                    SaveOutgoingX(4 + count - i, i - 1);
                }
                SaveOutgoingX(3, count - 1);
                SaveOutgoingX(1, count);
                owner.MoveToX0(XRegisterTag, 4);
                var at = EmitBranchCall(calls[0], location);
                for (int i = 1; i < count; i++)
                {
                    owner.Op(Swap, YRegisterTag, count - 1 - i);
                    owner.Operand(XRegisterTag, 0);
                    ReloadOutgoingY(count, 1);
                    at = EmitBranchCall(calls[i], at);
                }

                // The last invocation consumes the shared context and the other field.
                // The two vacated upper slots retain the last two mapped elements.
                ReloadOutgoingY(count - 1, 2);
                ReloadOutgoingY(count, 1);
                SaveOutgoingX(0, count);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    count - 1
                );
                EmitRangeTrim(1, count);
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(final, at);
                EmitOwnedRecordHeap(count * ConsHeapWords + 4, 1);
                for (int i = count - 1; i >= 0; i--)
                {
                    int slot = i >= count - 2 ? i : count - 3 - i;
                    EmitFormatCons(
                        YRegisterTag,
                        slot,
                        i == count - 1 ? null : XRegisterTag,
                        1,
                        1
                    );
                }
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(resultTag);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(count);

                return true;
            }

            if (item is not Erlang.Pattern.Variable first || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable pair, Value: var expression },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom matchTag }, Erlang.Pattern.Variable value]
                        },
                        Value: Expr.Call
                        {
                            Arguments: [var prefix,
                            Expr.Tuple { Items: [var kind, Expr.Variable original] },
                            Expr.Variable state, var suffix]
                        } consume
                    } match, Expr.Variable output]
                }
                || !DistinctBindings(
                    first,
                    trailing,
                    context,
                    pair,
                    value
                ) || original.Name != pair.Name
                || state.Name != context.Name || !HasOrdinaryClosedTryTarget(consume) || output.Name != value.Name
                || ReadProviderTuple(expression) is not { Items: [Expr.Literal { Value: Atom result }, Expr.Call left, Expr.Call right] }
                || !MatchesVariables(left.Arguments, first, context) || !MatchesVariables(right.Arguments, trailing, context)
                || !HasOrdinaryClosedTryTarget(left) || !HasOrdinaryClosedTryTarget(right)
                || !TryFoldSourceConstant(prefix, out var key) || !TryFoldSourceConstant(kind, out var label)
                || !TryFoldSourceConstant(suffix, out var extra))
            {
                return false;
            }

            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                source,
                3
            );
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(0, 1, 1);
            EmitRangeProjection(0, 2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            var previous = EmitBranchCall(left, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(1, 1);
            previous = EmitBranchCall(right, previous);
            EmitOwnedRecordHeap(4 + 3, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(result);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(label);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(1, 2);
            owner.EmitConstant(extra, 3);
            EmitRangeTrim(2, 0);
            owner.EmitConstant(key, 0);
            EmitBranchCall(consume, previous);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                0,
                matchTag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn(0);
            EmitColumnMatchFailure(
                invalid,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
