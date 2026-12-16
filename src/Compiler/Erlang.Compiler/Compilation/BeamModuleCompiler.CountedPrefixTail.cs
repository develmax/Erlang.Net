using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasCountedListSeeds(FunctionDefinition function, Expr.Call recurse, out long floor)
        {
            long? first = null;
            bool valid = HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (ReferenceEquals(call, recurse))
                {
                    return true;
                }

                if (call.Arguments is not [Expr.Variable list, Expr.Literal { Value: Integer origin }]
                    || TermOrderLowerBound(origin) is not long seed || seed < 0 || seed > long.MaxValue - ListLengthTypeMaximum)
                {
                    return false;
                }

                first = first.HasValue ? Math.Min(seed, first.Value) : seed;

                return caller.Clauses.SelectMany(c => LocalFunctionEntries.Walk(c.Body)).OfType<Expr.Case>()
                    .SelectMany(c => c.Clauses).Any(row => ReferenceEquals(row.Body, call)
                        && row.Guard is Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: var measure }
                        && IsDirectStateBif(measure, AutoImportNames.Length, list.Name));
            }
            );

            floor = first.GetValueOrDefault();

            return valid && first.HasValue;
        }

        private bool TryEmitCountedPrefixTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [var nil, Erlang.Pattern.Variable _], Guard: null, Body: var empty },
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal marker], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable position
                    ], Guard: null,
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Right: Expr.Variable suffix,
                        Left: Expr.Call
                        {
                            Arguments: [
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Literal { Value: Integer total },
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus, Left: Expr.Variable count, Right: Expr.Call length
                                } sum
                            } difference, var pad
                        ]
                        } generate
                    }
                },
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable index
                    ], Guard: null,
                    Body: Expr.List
                    {
                        Items: [Expr.Variable item], Tail: Expr.Call
                        {
                            Arguments: [Expr.Variable next, Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer increment }
                            } step]
                        } recurse
                    }
                }]
                || !IsEmptyListPattern(nil) || !IsNilExpression(empty) || !DistinctBindings(tail, position)
                || !DistinctBindings(head, rest, index) || suffix.Name != tail.Name || position.Name != count.Name
                || !IsUnaryBif(length, AutoImportNames.Length, tail) || !TryFoldSourceConstant(pad, out var fill)
                || !BindActionCall(ref generate) || item.Name != head.Name || next.Name != rest.Name
                || index.Name != previous.Name || increment.Value <= 0 || !HasOrdinaryClosedTryTarget(recurse)
                || recurse.Function != function.Name || !HasCountedListSeeds(function, recurse, out long floor))
            {
                return false;
            }

            int another = Label();
            int done = Label();
            EmitProjectList(
                0,
                2,
                0,
                done
            );
            EmitProjectionTest(ExactEqualTest, 2, another);
            owner.LiteralOperand(marker.Value);
            owner.EmitCallLine(length, default);
            EmitMeasuredList(
                0,
                2,
                0,
                2
            );
            var at = EmitLocatedOperator(sum, CallLocation(length, location));
            EmitCheckedArithmetic(sum.Operator, 3);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: floor);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.Operand(XRegisterTag, 1);
            at = EmitLocatedOperator(difference, at);
            EmitCheckedArithmetic(difference.Operator, 2);
            owner.LiteralOperand(total);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: floor);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(fill, 1);
            EmitBranchCall(generate, at);
            ReloadOutgoingY(0, 1);
            EmitAppendTail(1);
            Mark(another);
            at = EmitLocatedOperator(step, default);
            EmitCheckedArithmetic(step.Operator, 3);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: floor);
            owner.LiteralOperand(increment);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            EmitBranchCall(recurse, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
