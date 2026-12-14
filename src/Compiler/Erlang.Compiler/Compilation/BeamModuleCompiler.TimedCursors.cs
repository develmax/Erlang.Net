using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTimedSelfReply(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable pid], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable to,
                            Right: Expr.Tuple { Items: [Expr.Literal key, Expr.Call self] }
                        } send,
                        Expr.Receive
                        {
                            Timeout: Expr.Literal { Value: Integer timeout }, After: Expr.Literal expired, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal token], Body: Expr.Literal accepted }]
                        }]
                    }
                }]
                || IsWildcard(pid) || pid.Name != to.Name || !IsReceiverSelf(self) || timeout.Value.Sign < 0 || timeout.Value > uint.MaxValue)
            {
                return false;
            }
            int scan = Label();
            int skip = Label();
            int wait = Label();
            EmitFrameAllocation(1, 0, 3);
            EmitReceiverSelf(1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(key.Value);
            owner.Operand(XRegisterTag, 1);
            EmitMessageSource(send, location);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(token.Value);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(accepted.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.LiteralOperand(timeout);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(expired.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitOptionalAppendSend(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Literal { Value: Atom yes }],
                    Body: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, var suffix] } prepare
                },
                {
                    Guard: Expr.Call { Function: AutoImportNames.IsList } guard, Patterns: [
                        Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, Erlang.Pattern.Variable z],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable arg, Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.Variable original, Right: Expr.Variable end
                        } append, Expr.Literal next]
                    } finish
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable to, Erlang.Pattern.Variable value, Erlang.Pattern.Literal { Value: Atom no }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable pid, Right: Expr.Tuple
                            {
                                Items: [Expr.Literal key, Expr.Variable message]
                            }
                        } send, Expr.Literal result]
                    }
                }]
                || !DistinctBindings(a, b) || !DistinctBindings(x, y, z) || !DistinctBindings(to, value) || yes.Equals(no)
                || first.Name != a.Name || second.Name != b.Name || !TryFoldSourceConstant(suffix, out var defaultValue)
                || !owner.ResolvesErlangBif(guard) || !MatchesVariables(guard.Arguments, z) || arg.Name != x.Name
                || original.Name != y.Name || end.Name != z.Name || pid.Name != to.Name || message.Name != value.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            int list = Label();
            int direct = Label();
            owner.EmitAtomTest(2, yes.Name, list);
            owner.EmitConstant(defaultValue, 2);
            EmitPreparedTail(prepare, location);
            Mark(list);
            owner.Op(IsList, LabelTag, direct);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, append.Operator, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(next.Value, 2);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(finish, 1, at);
            Mark(direct);
            owner.EmitAtomTest(2, no.Name, failure);
            EmitFrameAllocation(2, 0, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(key.Value);
            owner.Operand(XRegisterTag, 1);
            EmitMessageSource(send, location);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private sealed record DelimitedReverse(
            Expr.Call Reverse,
            Term Stop,
            Term Prefix,
            Expr.Call Next
        );

        private DelimitedReverse? ReadDelimitedReverse(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal stop], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable acc], Body: Expr.Tuple
                        {
                            Items: [
                            Expr.List { Items: [Expr.Literal prefix], Tail: Expr.Call reverse }, Expr.Variable same]
                        }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable input], Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable suffix, Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable original }]
                        } next
                }]
                || !DistinctBindings(tail, acc) || !DistinctBindings(item, rest, input) || tail.Name != same.Name
                || !MatchesVariables(reverse.Arguments, acc) || !TryResolveOrdinaryCallTarget(reverse, out _)
                || next.Function != function.Name || suffix.Name != rest.Name || head.Name != item.Name || original.Name != input.Name
                || owner.IsDeclaredNative((function.Name, 2)))
            {
                return null;
            }

            return new(
                reverse,
                stop.Value,
                prefix.Value,
                next
            );
        }

        private bool TryEmitDelimitedReverse(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadDelimitedReverse(function) is not { } plan)
            {
                return false;
            }
            int next = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(plan.Stop);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(plan.Reverse, location);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            EmitBranchCons(() => owner.LiteralOperand(plan.Prefix), 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(next);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            EmitPreparedTail(plan.Next, location);

            return true;
        }

        private sealed record BoundedPrefix(
            Expr.Call Delegate,
            Integer Marker,
            Term Seed,
            (long Low, long High) Short,
            (long Low, long High) Long,
            Term Tag,
            Atom Error
        );

        private BoundedPrefix? ReadBoundedPrefix(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable tested], Tail: Erlang.Pattern.Variable tail }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual, Left: Expr.Variable selector,
                        Right: Expr.Literal { Value: Integer marker }
                    },
                    Body: Expr.Call { Arguments: [Expr.Variable input, var initial] } delegated
                },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first], Tail: Erlang.Pattern.Variable rest }],
                    Guard: var shortGuard, Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable same] }
                },
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head, Erlang.Pattern.Variable option],
                        Tail: Erlang.Pattern.Variable suffix
                    }], Guard: var longGuard,
                    Body: Expr.Tuple { Items: [Expr.List { Tail: null } pair, Expr.Variable returned] }
                },
                { Patterns: [Erlang.Pattern.Variable], Guard: null, Body: Expr.Literal { Value: Atom error } }]
                || !DistinctBindings(tested, tail) || !DistinctBindings(first, rest) || !DistinctBindings(head, option, suffix)
                || selector.Name != tested.Name || tail.Name != input.Name || !TryFoldSourceConstant(initial, out var seed)
                || !TryResolveOrdinaryCallTarget(delegated, out _) || same.Name != rest.Name || returned.Name != suffix.Name
                || !MatchesVariables(pair.Items, head, option) || CursorBounds(shortGuard, first) is not { } low
                || CursorBounds(longGuard, head) is not { } high || low.High >= high.Low)
            {
                return null;
            }

            return new(
                delegated,
                marker,
                seed,
                low,
                high,
                tag.Value,
                error
            );
        }

        private bool TryEmitBoundedPrefixPair(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadBoundedPrefix(function) is not { } plan)
            {
                return false;
            }
            int range = Label();
            int longer = Label();
            int miss = Label();
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(NumericEqualTest, LabelTag, range);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Marker);
            owner.EmitConstant(plan.Seed, 1);
            EmitPreparedTail(plan.Delegate, location);
            Mark(range);
            Bounds(plan.Short, null, longer);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(longer);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            Bounds(plan.Long, plan.Short.High, miss);
            EmitOwnedRecordHeap(2 * ConsHeapWords + 3, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(miss);
            owner.EmitLiteralReturn(plan.Error);

            return true;

            void Bounds((long Low, long High) bounds, long? known, int above)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, miss);
                if (known is long minimum)
                {
                    owner.EmitTypedRegister(1, AnyTypeBits, lower: minimum);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }
                owner.LiteralOperand(new Integer(bounds.Low));
                owner.Op(IsGreaterOrEqual, LabelTag, above);
                owner.LiteralOperand(new Integer(bounds.High));
                owner.EmitTypedRegister(1, AnyTypeBits, lower: bounds.Low);
            }
        }
    }
}
