using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Prove the input domains from every seed and both back edges.
        // The tail of a proper list remains proper. Consing onto the old
        // accumulator, resetting it and reversing it preserve that fact.
        private bool TryEmitTwoStageFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var endA, Erlang.Pattern.Literal { Value: Integer a },
                    Erlang.Pattern.Variable before, var nilA],
                    Body: Expr.Tuple { Items: [Expr.Call finishA, var noSecond] }
                },
                {
                    Guard: null, Patterns: [var endB, Erlang.Pattern.Literal { Value: Integer b },
                    Erlang.Pattern.Variable after, Erlang.Pattern.Variable held],
                    Body: Expr.Tuple { Items: [Expr.Variable saved, Expr.Call finishB] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal key], Tail: Erlang.Pattern.Variable ignored },
                    Erlang.Pattern.Literal a0, var blank, var nilB], Body: var bad
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal same],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Literal a1, Erlang.Pattern.Variable first, var nilC],
                    Body: Expr.Call { Arguments: [Expr.Variable rest, Expr.Literal b1, var reset, Expr.Call convert] } advance
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable item],
                        Tail: Erlang.Pattern.Variable more
                    }, Erlang.Pattern.Variable stage, Erlang.Pattern.Variable part,
                    Erlang.Pattern.Variable old],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable suffix, Expr.Variable mode,
                        Expr.List { Items: [Expr.Variable element], Tail: Expr.Variable acc }, Expr.Variable keep]
                    } repeat
                }]
                || !IsEmptyListPattern(endA) || !IsEmptyListPattern(endB) || !IsEmptyListPattern(nilA)
                || !IsEmptyListPattern(nilB) || !IsEmptyListPattern(nilC) || !IsEmptyListPattern(blank)
                || !IsWildcard(ignored) || IsWildcard(before) || !IsNilExpression(reset)
                || a.Value >= b.Value || a.Value < BeamBinaryExtractRangeLimits.MinimumEncodedInteger
                || b.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || !a.Equals(a0.Value) || !a.Equals(a1.Value) || !b.Equals(b1.Value)
                || !key.Value.Equals(same.Value) || !DistinctBindings(after, held) || held.Name != saved.Name
                || !DistinctBindings(tail, first) || rest.Name != tail.Name
                || !DistinctBindings(
                    item,
                    more,
                    stage,
                    part,
                    old
                ) || more.Name != suffix.Name
                || stage.Name != mode.Name || item.Name != element.Name || part.Name != acc.Name || old.Name != keep.Name
                || !MatchesVariables(finishA.Arguments, before) || !MatchesVariables(finishB.Arguments, after)
                || !MatchesVariables(convert.Arguments, first) || !IsListReverse(convert)
                || !BindColumnCall(ref finishA) || !BindColumnCall(ref finishB)
                || !TryFoldSourceConstant(noSecond, out var missing) || !TryFoldSourceConstant(bad, out var invalid)
                || !HasOrdinaryClosedTryTarget(advance) || !HasOrdinaryClosedTryTarget(repeat)
                || repeat.Function != function.Name || advance.Function != function.Name)
            {
                return false;
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(function, 4, Accept) || !seeded)
            {
                return false;
            }

            int split = Label();
            int collect = Label();
            int end = Label();
            int restore = Label();
            int second = Label();
            EmitProjectList(
                0,
                4,
                0,
                end
            );
            EmitExactInput(4, key.Value, collect);
            owner.Op(ExactEqualTest, LabelTag, collect);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                (long)a.Value,
                (long)b.Value
            );
            owner.LiteralOperand(a);
            CheckNil(2, split);
            CheckNil(3, collect);
            owner.EmitLiteralReturn(invalid);

            Mark(split);
            CheckNil(3, collect);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(convert, location);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(b, 1);
            owner.Op(Move, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            ReloadOutgoingY(0, 0);
            EmitTerminalCallTail(
                advance,
                null,
                true,
                1
            );

            Mark(collect);
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 4), 2, 2);
            EmitPreparedTail(repeat, location);

            Mark(end);
            EmitExactInput(1, a, second);
            CheckNil(3, restore);
            EmitFrameAllocation(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(finishA, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(missing);
            owner.EmitFrameReturn(0);

            Mark(restore);
            owner.EmitConstant(a, 1);
            owner.EmitConstant(Nil.Value, 0);
            JumpTo(failure);

            Mark(second);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(finishB, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;

            bool Accept(FunctionDefinition caller, Expr.Call call)
            {
                if (ReferenceEquals(call, repeat) || ReferenceEquals(call, advance))
                {
                    return true;
                }

                if (call.Arguments is not [Expr.Call seed, Expr.Literal start, var empty, var last]
                    || !IsListReverse(seed) || !a.Equals(start.Value) || !IsNilExpression(empty) || !IsNilExpression(last))
                {
                    return false;
                }

                seeded = true;

                return true;
            }

            void CheckNil(int register, int reject)
            {
                owner.Op(IsNil, LabelTag, reject);
                owner.EmitTypedRegister(register, ProperListTypeBits);
            }
        }
    }
}
