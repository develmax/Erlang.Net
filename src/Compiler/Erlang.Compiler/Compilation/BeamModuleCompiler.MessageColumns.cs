using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedColumnProjection(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity != 2 || function.Clauses.Count < 3)
                return false;

            var keys = new Dictionary<Atom, (int Width, int Position)>();
            foreach (var clause in function.Clauses)
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, var pattern], Body: Expr.Variable output }
                    || output.Name == VariableScopeNames.Wildcard || keys.ContainsKey(key))
                    return false;

                if (pattern is Erlang.Pattern.Variable variable && variable.Name == output.Name)
                    keys.Add(key, (0, 0));
                else if (pattern is Erlang.Pattern.Tuple tuple && IndependentVariables(tuple.Items)
                    && Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable field && field.Name == output.Name) is int index and >= 0)
                    keys.Add(key, (tuple.Items.Count, index));
                else
                    return false;
            }

            if (keys.Values.All(item => item.Width == 0))
                return false;

            var paths = keys.Values.Distinct().OrderByDescending(item => item.Width != 0).ToDictionary(item => item, _ => Label());
            EmitAtomMatrixSelection(0, failure, keys.OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(pair => (pair.Key, paths[pair.Value])));
            foreach (var (operation, label) in paths)
            {
                Mark(label);
                if (operation.Width == 0)
                    owner.MoveToX0(XRegisterTag, 1);
                else
                {
                    EmitTupleArityGuard(1, operation.Width, failure);
                    owner.EmitTuplePart(1, operation.Position, 0);
                }

                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool TryEmitProjectedSelfMessage(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity is < 1 or > 2 || function.Clauses is not [
                    {
                        Guard: null, Patterns: [.., Erlang.Pattern.Tuple tuple] inputs,
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Variable destination,
                                Right: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom tag }, .., Expr.Call
                                    {
                                        Function: AutoImportNames.Self, Arguments: []
                                    } self]
                                } message
                            } send, var continuation]
                        }
                    }]
                || message.Items.Count != function.Arity + 1 || !owner.ResolvesErlangBif(self)
                || !IndependentVariables(tuple.Items.Concat(inputs.SkipLast(1))) || destination.Name == VariableScopeNames.Wildcard
                || !MatchesVariables(message.Items.Skip(1).SkipLast(1).ToArray(), inputs.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray()))
                return false;

            int index = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable recipient && recipient.Name == destination.Name);
            if (index < 0)
                return false;

            int source = function.Arity - 1;
            var tail = continuation as Expr.Call;
            if (tail is not null)
            {
                if (tail.Arguments.Count != 0 || !TryResolveOrdinaryCallTarget(tail, out _))
                    return false;
            }
            else if (continuation is not Expr.Receive
            {
                Timeout: null, After: null, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom },
                    Erlang.Pattern.Variable value]
                        }], Body: Expr.Variable returned
                    }]
            }
                || IsWildcard(value) || value.Name != returned.Name || !IndependentVariables(tuple.Items.Concat(inputs.SkipLast(1)), value))
                return false;

            EmitTupleArityGuard(source, tuple.Items.Count, failure);
            EmitFrameAllocation(function.Arity, 0, message.Items.Count + 1);
            EmitReceiverSelf(function.Arity);
            owner.EmitTupleHeader(XRegisterTag, message.Items.Count, 1 - source);
            owner.LiteralOperand(tag);
            if (source != 0)
                owner.Operand(XRegisterTag, 0);

            owner.Operand(XRegisterTag, function.Arity);
            owner.EmitTuplePart(source, index, source);
            if (source != 0)
            {
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }

            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            if (tail is not null)
            {
                EmitProtectedProjectionTail(tail, 0, at);

                return true;
            }

            var reply = (Erlang.Pattern.Tuple)((Expr.Receive)continuation).Clauses[0].Patterns[0];
            int scan = Label();
            int next = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                (Atom)((Erlang.Pattern.Literal)reply.Items[0]).Value,
                next
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(0);
            Mark(next);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }

        private bool TryEmitProjectedMessagePair(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [.., Erlang.Pattern.Tuple tuple] inputs, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable first, Right: var initial } before,
                        Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Variable second, Right: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom tag }, ..]
                                } message
                            } after, var answer]
                        }
                    }]
                || !IndependentVariables(tuple.Items.Concat(inputs.SkipLast(1))) || !TryFoldSourceConstant(initial, out var token)
                || !TryFoldSourceConstant(answer, out var result) || message.Items.Count != function.Arity
                || !MatchesVariables(message.Items.Skip(1).ToArray(), inputs.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray()))
                return false;

            int a = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable x && !IsWildcard(x) && x.Name == first.Name);
            int b = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable x && !IsWildcard(x) && x.Name == second.Name);
            if (a < 0 || b < 0)
                return false;

            int slots = function.Arity;
            EmitTupleArityGuard(slots - 1, tuple.Items.Count, failure);
            EmitFrameAllocation(slots, slots);
            for (int slot = 0; slot < slots; slot++)
                SaveOutgoingX(slots - slot - 1, slot);

            owner.EmitTuplePart(slots - 1, a, 0);
            owner.EmitConstant(token, 1);
            var at = location;
            owner.EmitArithmeticLine(before.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            EmitOwnedRecordHeap(message.Items.Count + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, message.Items.Count, 1);
            owner.LiteralOperand(tag);
            for (int slot = slots - 1; slot > 0; slot--)
                owner.Operand(YRegisterTag, slot);

            owner.EmitTuplePart(
                0,
                b,
                0,
                YRegisterTag
            );
            EmitRangeTrim(slots, 0);
            owner.EmitArithmeticLine(after.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
