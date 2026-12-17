using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A guard comparing the head with a capture can consume the input
        // immediately. Both successor edges continue with the same X0 tail.
        private bool TryEmitCapturedEqualityFilter(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.Arity != 2 || !function.HasProperListResult
                || function.Clauses[0] is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable key],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable head, Right: Expr.Variable test
                    } compare,
                    Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Call next }
                }
                || !DistinctBindings(item, tail, key) || head.Name != item.Name || value.Name != item.Name
                || test.Name != key.Name || !IsThreadEdge(next, function)
                || !MatchesVariables(next.Arguments, tail, key)
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            int skip = Label();
            int empty = Label();
            EmitProjectList(
                0,
                2,
                0,
                empty
            );
            owner.Op(compare.Operator == ErlangOperators.NumericEqual ? NumericEqualTest : ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitRecursiveCons(entry, 2);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 2);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitSingletonFilterComparison(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Call { Arguments: [Expr.Call { Arguments: [] } producer, Expr.Variable capture] } filter,
                        Right: Expr.List { Items: [Expr.Variable value], Tail: null }
                    } compare
                }]
                || IsWildcard(key) || capture.Name != key.Name || value.Name != key.Name
                || !HasOrdinaryClosedTryTarget(filter)
                || localFunctions[(filter.Function, 2)] is not { IsRecursiveListMapper: true, HasProperListResult: true })
            {
                return false;
            }

            bool safe = producer.Function == AutoImportNames.Nodes && owner.ResolvesErlangBif(producer);
            if (!TryResolveOrdinaryCallTarget(producer, out var module) && !safe)
            {
                return false;
            }

            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = location;
            if (safe)
            {
                Call(ErlangModuleNames.Module, producer.Function, 0);
            }
            else
            {
                at = EmitBranchCall(producer with
                {
                    Module = module
                }, at);
            }

            ReloadOutgoingY(0, 1);
            EmitBranchCall(filter, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, compare.Operator, 2));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.EmitTypedRegister(1, ConsTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        // A tuple walk uses the aggregate only while forming the action
        // arguments. Save the tail and invariant before projecting fields.
        private bool TryEmitTupleEffectWalk(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var ignored, Erlang.Pattern.List { Items: [], Tail: null }], Body: var terminal },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state,
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Call next] }
                }]
                || !(IsWildcard(ignored) || ignored is Erlang.Pattern.Any or Erlang.Pattern.Variable)
                || !TryFoldSourceConstant(terminal, out var result)
                || !IsThreadEdge(next, function) || !MatchesVariables(next.Arguments, state, tail)
                || !TryResolveOrdinaryCallTarget(effect, out var module)
                || tuple.Items.Count < 3 || tuple.Items.Count + 1 >= FirstReservedXRegister
                || !tuple.Items.All(item => item is Erlang.Pattern.Variable)
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            var arguments = tuple.Items.Cast<Erlang.Pattern.Variable>().Prepend(state).ToArray();
            if (!DistinctBindings([.. arguments, tail]) || !MatchesVariables(effect.Arguments, arguments))
            {
                return false;
            }

            int empty = Label();
            EmitProjectList(
                1,
                2,
                3,
                empty
            );
            owner.EmitTupleCheck(2, tuple.Items.Count, failure);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                owner.EmitTuplePart(2, i, i == 1 ? 0 : i + 1);
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(1, 0);
            EmitBranchCall(effect with
            {
                Module = module
            }, location);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(entry, 2, 2);
            Mark(empty);
            EmitProjectionTest(IsNil, 1, failure);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
