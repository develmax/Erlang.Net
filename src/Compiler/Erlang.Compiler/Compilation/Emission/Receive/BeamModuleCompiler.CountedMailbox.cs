using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCountedMailbox(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable count, Erlang.Pattern.Variable state],
                        Body: Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom request },
                                Erlang.Pattern.Variable incoming]
                                }], Body: Expr.Case
                                {
                                    Value: Expr.Variable selector, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer threshold }],
                                        Body: Expr.Call { Arguments: [Expr.Literal replacement, Expr.Call put] } enqueue
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable remaining], Body: Expr.Sequence
                                        {
                                            Items: [
                                        Expr.Call accept, Expr.Call
                                            {
                                                Arguments: [Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Minus, Left: Expr.Variable before,
                                                    Right: Expr.Literal { Value: Integer decrease }
                                                } decrement, Expr.Variable unchanged]
                                            } consume]
                                        }
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom release }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Call get, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal empty,
                                        Erlang.Pattern.Variable initial]
                                        }], Body: Expr.Call
                                        {
                                            Arguments: [
                                            Expr.Binary
                                            {
                                                Operator: ErlangOperators.Plus, Left: Expr.Variable old,
                                                Right: Expr.Literal { Value: Integer increase }
                                            } increment, Expr.Variable fresh]
                                        } replenish
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom present }, Erlang.Pattern.Variable item]
                                            },
                                        Erlang.Pattern.Variable next]
                                        }], Body: Expr.Sequence { Items: [Expr.Call serve, Expr.Call advance] }
                                    }]
                                } choice
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }], Body: var result }]
                        }
                    }]
                || !DistinctBindings(
                    count,
                    state,
                    incoming,
                    remaining
                ) || !DistinctBindings(count, state, initial) || !DistinctBindings(
                    count,
                    state,
                    item,
                    next
                )
                || !MatchesVariables(put.Arguments, incoming, state) || selector.Name != count.Name || !MatchesVariables(accept.Arguments, incoming)
                || before.Name != remaining.Name || unchanged.Name != state.Name || !MatchesVariables(get.Arguments, state) || old.Name != count.Name
                || initial.Name != fresh.Name || !MatchesVariables(serve.Arguments, item) || !MatchesVariables(advance.Arguments, count, next)
                || release.Equals(stop) || empty.Value is TupleTerm || !TryFoldSourceConstant(result, out var answer)
                || !new[] { enqueue, put, accept, consume, get, replenish, serve, advance }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int scan = Label();
            int immediate = Label();
            int scalar = Label();
            int halt = Label();
            int ready = Label();
            int vacant = Label();
            int skip = Label();
            int wait = Label();
            int invalid = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                2,
                request,
                skip,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.Op(ExactEqualTest, LabelTag, immediate);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(threshold);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(2, 0);
            var at = EmitBranchCall(put, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(replacement.Value, 0);
            EmitProtectedProjectionTail(enqueue, 0, at);
            Mark(immediate);
            at = EmitBranchCall(accept, location);
            Adjust(
                decrement,
                decrease,
                consume,
                at
            );
            Mark(scalar);
            EmitTagPair(
                0,
                release,
                ready,
                stop,
                halt,
                skip
            );
            Mark(halt);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(2);
            Mark(ready);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(0, 0);
            ClearDetailSlots(0);
            at = EmitBranchCall(get, location);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 0);
            EmitProjectionTest(IsTuple, 1, vacant);
            EmitDetailRecordTest(
                1,
                2,
                present,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(1, 1, 0);
            var last = EmitBranchCall(serve, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(advance, 2, last);
            Mark(vacant);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(empty.Value);
            Adjust(
                increment,
                increase,
                replenish,
                at
            );
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;

            void Adjust(
                Expr.Binary operation,
                Integer delta,
                Expr.Call recur,
                BeamSourceLocation previous
            )
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                EmitCheckedArithmetic(operation.Operator, 0);
                owner.Operand(YRegisterTag, 1);
                owner.LiteralOperand(delta);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(0, 1);
                EmitProtectedProjectionTail(recur, 2, previous);
            }
        }
    }
}
