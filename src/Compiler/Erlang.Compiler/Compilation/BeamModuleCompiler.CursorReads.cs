using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEscapedCursorItem(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal escape], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable position
                    ], Body: Expr.Call special
                },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: { } unused }, var skip],
                    Guard: { } guard, Body: var invalid
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable index
                    ], Body: Expr.Tuple tuple
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: var absent }
            ]
                || !DistinctBindings(rest, position) || !MatchesVariables(special.Arguments, rest, position)
                || !TryResolveOrdinaryCallTarget(special, out var module)
                || !IndependentVariables([unused, skip], item) || IsWildcard(item)
                || ReadInclusiveListIntegerBound(guard, item.Name, false) is not long high
                || !TryFoldSourceConstant(invalid, out var rejected) || !DistinctBindings(head, tail, index)
                || !MatchesVariables(
                    tuple.Items,
                    head,
                    tail,
                    index
                ) || !IsEmptyListPattern(nil)
                || !TryFoldSourceConstant(absent, out var missing))
            {
                return false;
            }

            int check = Label();
            int ordinary = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, check);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(escape.Value);
            EmitRegisterTailTarget(special with { Module = module }, 2);
            Mark(check);
            owner.Op(IsGreaterOrEqual, LabelTag, ordinary);
            owner.LiteralOperand(Term.I(high));
            owner.Operand(XRegisterTag, 2);
            owner.EmitLiteralReturn(rejected);
            Mark(ordinary);
            EmitCursorTuple(2, 0);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(missing);

            return true;
        }

        private void EmitCursorTuple(int item, int suffix, bool retained = false)
        {
            EmitOwnedRecordHeap(4, retained ? 1 : Math.Max(2, Math.Max(item, suffix) + 1));
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, item);
            owner.Operand(retained ? YRegisterTag : XRegisterTag, suffix);
            owner.Operand(retained ? YRegisterTag : XRegisterTag, 1);
            if (retained)
            {
                owner.EmitFrameReturn(2);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }
        }

        private sealed record CursorRead(
            Expr.Call Read,
            Erlang.Pattern.Variable Item,
            Erlang.Pattern.Variable Suffix,
            Erlang.Pattern.Variable Position,
            Expr Success
        );

        private CursorRead? ReadCursorRead(Clause row, Erlang.Pattern.Variable input, Erlang.Pattern.Variable index)
        {
            if (row is not
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable rest, Erlang.Pattern.Variable next] }
                                ], Body: var success
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }
                        ]
                    }
                }
                || !HasUnconditionalParameters(row) || !MatchesVariables(read.Arguments, input, index)
                || !HasOrdinaryClosedTryTarget(read) || !HasTupleResult([read], null)
                || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), item, rest, next])
                || !IndependentVariables(row.Patterns, other) || IsWildcard(other) || other.Name != same.Name)
            {
                return null;
            }

            return new(
                read,
                item,
                rest,
                next,
                success
            );
        }

        private void EmitCursorRead(CursorRead plan, int arity, int failure)
        {
            EmitFrameAllocation(arity, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                arity - 1,
                XRegisterTag,
                1
            );
            EmitBranchCall(plan.Read, location);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
        }

        private bool TryEmitSingleCursorRead(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal blocked], Tail: { } ignored }, var a, var b],
                    Body: var invalid
                },
                { Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable stack, Erlang.Pattern.Variable start] } row
            ] || !IndependentVariables([ignored, a, b]) || !TryFoldSourceConstant(invalid, out var rejected)
                || ReadCursorRead(row, input, start) is not { } plan
                || ReadCursorToken(
                    plan.Success,
                    plan.Suffix,
                    stack,
                    start,
                    plan.Position,
                    plan.Item
                ) is not { } token)
            {
                return false;
            }

            int run = Label();
            int other = Label();
            owner.EmitNonemptyList(0, run);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.Op(ExactEqualTest, LabelTag, run);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(blocked.Value);
            owner.EmitLiteralReturn(rejected);
            Mark(run);
            EmitCursorRead(plan, 3, other);
            EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(token.Tag);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                YRegisterTag,
                1,
                1
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedFrameTail(new EntryCall(
                token.Next,
                null,
                [],
                []
            ), location, 2);
            Mark(other);
            owner.EmitFrameReturn(2);

            return true;
        }

        private (long Lower, long Upper)? ReadLoopArgumentBounds(FunctionDefinition function, int index, Expr.Call step)
        {
            long lower = long.MaxValue;
            long upper = long.MinValue;
            if (!HasOnlyLocalCalls(function, function.Arity, Visit) || lower > upper)
            {
                return null;
            }

            return (lower, upper);

            bool Visit(FunctionDefinition caller, Expr.Call call)
            {
                if (ReferenceEquals(step, call))
                {
                    return true;
                }
                if (call.Arguments[index] is Expr.Literal { Value: Integer value }
                    && value.Value >= long.MinValue && value.Value <= long.MaxValue)
                {
                    lower = Math.Min(lower, (long)value.Value);
                    upper = Math.Max(upper, (long)value.Value);

                    return true;
                }
                if (caller.Clauses is not [{ Guard: null, Body: Expr.Call wrapper } clause]
                    || !ReferenceEquals(call, wrapper) || !HasUnconditionalParameters(clause)
                    || call.Arguments[index] is not Expr.Variable forwarded)
                {
                    return false;
                }
                int arg = Array.FindIndex(clause.Patterns.ToArray(),
                    p => p is Erlang.Pattern.Variable field && !IsWildcard(field) && field.Name == forwarded.Name);
                if (arg < 0 || ReadPrivateIntegerBounds(caller, arg) is not { } limits)
                {
                    return false;
                }
                lower = Math.Min(lower, limits.Lower);
                upper = Math.Max(upper, limits.Upper);

                return true;
            }
        }

        private bool TryEmitDelimitedCursorRead(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable marker], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable run, Erlang.Pattern.Variable delimiter, Erlang.Pattern.Variable index
                    ],
                    Body: Expr.Tuple { Items: [var finish, Expr.Variable suffix, Expr.Variable position] }
                },
                { Guard: null, Patterns: [var empty, ..], Body: var failure } end,
                { Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable stack, Erlang.Pattern.Variable key, Erlang.Pattern.Variable start] } row
            ] || marker.Name != delimiter.Name || !DistinctBindings(
                marker,
                rest,
                run,
                index
            )
                || suffix.Name != rest.Name || position.Name != index.Name || ReadProjectionChain(finish, run.Name) is not { } chain
                || !IsEmptyListPattern(empty) || !IndependentVariables(end.Patterns.Skip(1)) || !TryFoldSourceConstant(failure, out var missing)
                || ReadCursorRead(row, input, start) is not
                {
                    Success: Expr.Call
                    {
                        Arguments: [
                    Expr.Variable tail, Expr.List { Items: [Expr.Variable ch], Tail: Expr.Variable previous },
                    Expr.Variable same, Expr.Variable next
                ]
                    } step
                } plan || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name
                || tail.Name != plan.Suffix.Name || ch.Name != plan.Item.Name || previous.Name != stack.Name
                || same.Name != key.Name || next.Name != plan.Position.Name || ReadLoopArgumentBounds(function, 2, step) is not { } range)
            {
                return false;
            }

            int nil = Label();
            int read = Label();
            int propagate = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.Op(ExactEqualTest, LabelTag, read);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                range.Lower,
                range.Upper
            );
            owner.Operand(XRegisterTag, 4);
            EmitFrameAllocation(6, 2);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(3, 1);
            owner.MoveToX0(XRegisterTag, 1);
            EmitProjectionChain(chain);
            EmitCursorTuple(0, 0, true);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, read);
            owner.EmitLiteralReturn(missing);
            Mark(read);
            EmitCursorRead(plan, 4, propagate);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(0, 0, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                YRegisterTag,
                1,
                1
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 3);
            owner.MoveToX0(XRegisterTag, 2);
            ReloadOutgoingY(0, 2);
            EmitPreparedFrameTail(new EntryCall(
                step,
                null,
                [],
                []
            ), location, 2);
            Mark(propagate);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
