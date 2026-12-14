using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitExtendedTaggedPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case { Value: Expr.Call read, Clauses: [var left, var right] }
                } row
            ] || !HasUnconditionalParameters(row) || !HasOrdinaryClosedTryTarget(read))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs) || !MatchesVariables(read.Arguments, inputs) || Inspect(left) is not { } yes
                || Inspect(right) is not { } no || yes.Tag.Equals(no.Tag) || yes.Keep != no.Keep
                || !HasOnlyProjectionOutcomes(read, [], [yes.Tag, no.Tag]))
            {
                return false;
            }

            int alternate = Label();
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(yes.Keep, 0);
            EmitBranchCall(read, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(1, yes.Tag.Name, alternate);
            Extend(yes.Tag);
            Mark(alternate);
            Extend(no.Tag);

            return true;

            (Atom Tag, int Keep)? Inspect(Clause arm)
            {
                if (arm is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable item] }],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom same }, Expr.Variable payload, Expr.Variable extra] }
                    } || !tag.Equals(same) || item.Name != payload.Name || !DistinctBindings([.. inputs, item]))
                {
                    return null;
                }
                int retained = Array.FindIndex(inputs, variable => variable.Name == extra.Name);

                return retained < 0 ? null : (tag, retained);
            }

            void Extend(Atom tag)
            {
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private sealed record CursorProduct(
            Expr.Call Read,
            Erlang.Pattern.Variable Stack,
            Erlang.Pattern.Variable Rest,
            Erlang.Pattern.Variable End,
            Expr.List Seed,
            Expr Next
        );

        private CursorProduct? ReadCursorProduct(
            Expr expression,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable position,
            HashSet<string> bound
        )
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable stack, Erlang.Pattern.Variable rest, Erlang.Pattern.Variable end] },
                        Value: Expr.Call { Arguments: [Expr.Variable head, Expr.List seed, Expr.Variable current] } read
                    }, var next
            ]
                }
                || head.Name != input.Name || current.Name != position.Name || !BindOnce(
                    bound,
                    stack,
                    rest,
                    end
                )
                || !HasOrdinaryClosedTryTarget(read) || !HasFixedTupleCallResult(read, 3))
            {
                return null;
            }

            return new(
                read,
                stack,
                rest,
                end,
                seed,
                next
            );
        }

        private Expr.Call? ReadCursorProductTail(CursorProduct plan, Erlang.Pattern.Variable previous, Erlang.Pattern.Variable start) =>
            plan.Next is Expr.Call tail && HasOrdinaryClosedTryTarget(tail)
                && MatchesVariables(
                    tail.Arguments,
                    plan.Rest,
                    plan.Stack,
                    previous,
                    start,
                    plan.End
                ) ? tail : null;

        private void EmitCursorProductTail(Expr.Call read, Expr.Call next)
        {
            var at = EmitBranchCall(read, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 4);
            ReloadOutgoingY(0, 3);
            owner.MoveToX0(XRegisterTag, 2);
            ReloadOutgoingY(1, 2);
            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), at, 2);
        }

        // Pack a reversed run of leading arguments before entering a scanner.
        // The accumulator and its initial position live across the call. The
        // last seed cell either fills X1 directly or needs one parallel swap.
        private bool TryEmitReversedSeed(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 4 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null } row] || !HasUnconditionalParameters(row))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var bound = inputs.Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            int width = inputs.Length - 3;
            if (!DistinctBindings(inputs)
                || ReadCursorProduct(
                    row.Body,
                    inputs[^3],
                    inputs[^1],
                    bound
                ) is not { Seed.Tail: null } plan
                || !MatchesVariables(plan.Seed.Items, inputs.Take(width).Reverse().ToArray())
                || ReadCursorProductTail(plan, inputs[^2], inputs[^1]) is not { } next)
            {
                return false;
            }

            EmitFrameAllocation(function.Arity, 2, width * ConsHeapWords);
            SaveOutgoingX(width + 2, 0);
            SaveOutgoingX(width + 1, 1);
            for (int i = 0; i < width; i++)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, i), i == 0 ? null : 0,
                    i > 0 && i == width - 1 ? 1 : 0);
            }

            if (width > 1)
            {
                owner.MoveToX0(XRegisterTag, width);
            }
            owner.MoveRegister(
                XRegisterTag,
                width + 2,
                XRegisterTag,
                2
            );
            if (width == 1)
            {
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }
            EmitCursorProductTail(plan.Read, next);

            return true;
        }

        private sealed record CursorToken(Expr.Call Next, Atom Tag);

        private CursorToken? ReadCursorToken(
            Expr expression,
            Erlang.Pattern.Variable rest,
            Erlang.Pattern.Variable stack,
            Erlang.Pattern.Variable start,
            Erlang.Pattern.Variable end,
            Erlang.Pattern.Variable value
        )
        {
            if (expression is not Expr.Call
                {
                    Arguments: [
                Expr.Variable suffix, Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable index, Expr.Variable item] }],
                        Tail: Expr.Variable previous
                    },
                Expr.Variable final
            ]
                } call || suffix.Name != rest.Name || previous.Name != stack.Name || index.Name != start.Name
                || item.Name != value.Name || final.Name != end.Name || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            return new(call, tag);
        }

        private sealed record CursorFault(Expr.Call Call, Term Reason);

        private CursorFault? ReadCursorFault(Expr expression, Erlang.Pattern.Variable start)
        {
            if (expression is not Expr.Call { Arguments: [var reason, Expr.Variable position] } call || position.Name != start.Name
                || !HasOrdinaryClosedTryTarget(call) || !TryFoldSourceConstant(reason, out var constant))
            {
                return null;
            }

            return new(call, constant);
        }

        private void EmitCursorFault(CursorFault fault, int start, int slots)
        {
            if (slots > 0)
            {
                ReloadOutgoingY(start, 1);
                owner.EmitConstant(fault.Reason, 0);
                EmitPreparedFrameTail(new EntryCall(
                    fault.Call,
                    null,
                    [],
                    []
                ), location, slots);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    start,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(fault.Reason, 0);
                EmitRegisterTailTarget(fault.Call, 2);
            }
        }

        private void EmitCursorToken(
            CursorToken token,
            int slots,
            bool product,
            int? valueSlot = null,
            Term? constant = null,
            bool retained = false
        )
        {
            EmitOwnedRecordHeap(4 + ConsHeapWords, valueSlot is null && constant is null ? 1 : 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(token.Tag);
            owner.Operand(YRegisterTag, 1);
            if (constant is not null)
            {
                owner.LiteralOperand(constant);
            }
            else
            {
                owner.Operand(valueSlot is null ? XRegisterTag : YRegisterTag, valueSlot ?? 0);
            }
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                2,
                1
            );
            if (product)
            {
                EmitSavedRecordField(0, 1, 0);
                EmitSavedRecordField(0, 2, 2);
            }
            else if (retained)
            {
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(0, 0);
            }
            else
            {
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(3, 0);
            }
            EmitPreparedFrameTail(new EntryCall(
                token.Next,
                null,
                [],
                []
            ), location, slots);
        }
    }
}
