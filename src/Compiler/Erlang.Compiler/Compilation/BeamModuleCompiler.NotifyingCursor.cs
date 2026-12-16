using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNotifyingCursor(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable cursor, Erlang.Pattern.Variable peer],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable input, var mode] } read, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: var end }], Body: Expr.Sequence
                                {
                                    Items: [
                            Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable done, Right: Expr.Tuple
                                        { Items: [var first, Expr.Call self, var payload] }
                                    } sendEnd, var result]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable item], Body: Expr.Sequence
                                {
                                    Items: [
                            Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable next, Right: Expr.Tuple
                                        { Items: [var second, Expr.Call other, Expr.Variable value] }
                                    } sendItem, Expr.Call recur]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(cursor, peer, item) || input.Name != cursor.Name || !BindActionCall(ref read)
                || done.Name != peer.Name || next.Name != peer.Name || value.Name != item.Name
                || !IsReceiverSelf(self) || !IsReceiverSelf(other) || !MatchesVariables(recur.Arguments, cursor, peer)
                || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur)
                || !TryFoldSourceConstant(first, out var endTag) || !TryFoldSourceConstant(second, out var itemTag)
                || !TryFoldSourceConstant(payload, out var last) || !TryFoldSourceConstant(mode, out var option)
                || !TryFoldSourceConstant(result, out var returned))
            {
                return false;
            }

            int more = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(option, 1);
            var at = EmitBranchCall(read, location);
            EmitColumnComparison(0, end, more);
            Notify(
                endTag,
                last,
                sendEnd,
                at
            );
            owner.EmitConstant(returned, 0);
            owner.EmitFrameReturn(0);
            Mark(more);
            Notify(
                itemTag,
                null,
                sendItem,
                at
            );
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(recur, 2, at);

            return true;

            void Notify(
                Term tag,
                Term? constant,
                Expr.Binary send,
                BeamSourceLocation previous
            )
            {
                int live = constant is null ? 1 : 0;
                EmitOwnedRecordHeap(4, live);
                EmitReceiverSelf(live);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, live);
                if (constant is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(constant);
                }

                ReloadOutgoingY(0, 0);
                if (constant is not null)
                {
                    EmitRangeTrim(2, 0);
                }

                owner.EmitArithmeticLine(send.SourceLine, ref previous);
                owner.instructions.WriteByte(Send);
            }
        }

        private bool TryEmitDiscriminatedPairList(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1 || function.Clauses.Count < 3)
            {
                return false;
            }

            Action? plain = null;
            var cases = new SortedDictionary<Term, Action>(Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple tuple],
                        Body: Expr.Call { Arguments: [var literal, Expr.List { Tail: null, Items: [Expr.Variable key, var item] }] } call
                    }
                    || !BindActionCall(ref call) || !TryFoldSourceConstant(literal, out var prefix)
                    || tuple.Items.Count is not (2 or 3) || tuple.Items[0] is not Erlang.Pattern.Variable first
                    || tuple.Items[^1] is not Erlang.Pattern.Variable second || key.Name != first.Name
                    || !DistinctBindings(first, second))
                {
                    return false;
                }

                if (item is Expr.Variable direct && direct.Name == second.Name)
                {
                    if (tuple.Items.Count == 2 && plain is null)
                    {
                        plain = () =>
                        {
                            EmitOwnedRecordHeap(4, 1);
                            owner.EmitTuplePart(0, 0, 1);
                            owner.EmitTuplePart(0, 1, 0);
                            EmitFormatCons(
                                XRegisterTag,
                                0,
                                null,
                                0,
                                0
                            );
                            EmitFormatCons(
                                XRegisterTag,
                                1,
                                XRegisterTag,
                                0,
                                1
                            );
                            owner.EmitConstant(prefix, 0);
                            EmitPreparedTail(call, owner.lastEmittedLine);
                        };
                    }
                    else if (tuple.Items.Count != 3 || tuple.Items[1] is not Erlang.Pattern.Literal { Value: Atom tag }
                        || !cases.TryAdd(
                            tag,
                            () =>
                        {
                            EmitOwnedRecordHeap(4, 4);
                            EmitFormatCons(
                                XRegisterTag,
                                3,
                                null,
                                0,
                                0
                            );
                            EmitFormatCons(
                                XRegisterTag,
                                1,
                                XRegisterTag,
                                0,
                                1
                            );
                            owner.EmitConstant(prefix, 0);
                            EmitPreparedTail(call, owner.lastEmittedLine);
                        }
                        ))
                    {
                        return false;
                    }
                }
                else if (tuple.Items.Count != 3 || tuple.Items[1] is not Erlang.Pattern.Literal { Value: Atom selector }
                    || item is not Expr.List { Items: [var head], Tail: Expr.Call nested }
                    || !MatchesVariables(nested.Arguments, second) || !BindActionCall(ref nested)
                    || !TryFoldSourceConstant(head, out var inserted) || !cases.TryAdd(
                        selector,
                        () =>
                    {
                        EmitFrameAllocation(4, 1);
                        SaveOutgoingX(1, 0);
                        owner.MoveToX0(XRegisterTag, 3);
                        var at = EmitBranchCall(nested, owner.lastEmittedLine);
                        EmitOwnedRecordHeap(6, 1);
                        owner.instructions.WriteByte(PutList);
                        owner.LiteralOperand(inserted);
                        owner.Operand(XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 0);
                        EmitFormatCons(
                            XRegisterTag,
                            0,
                            null,
                            0,
                            0
                        );
                        EmitFormatCons(
                            YRegisterTag,
                            0,
                            XRegisterTag,
                            0,
                            1
                        );
                        owner.EmitConstant(prefix, 0);
                        EmitProtectedProjectionTail(call, 1, at);
                    }
                    ))
                {
                    return false;
                }
            }

            if (plain is null || cases.Count < 2)
            {
                return false;
            }

            int tagged = Label();
            var arms = cases.Reverse().Select(kv => (Key: kv.Key, Label: Label(), Emit: kv.Value)).ToArray();
            int pair = Label();
            owner.EmitTupleArityDispatch(failure, [(2, pair), (3, tagged)]);
            Mark(tagged);
            for (int index = 0; index < 3; index++)
            {
                owner.EmitTuplePart(0, index, index + 1);
            }

            EmitLiteralBranches(2, failure, arms.Select(arm => (arm.Key, arm.Label)).ToArray());
            foreach (var arm in arms)
            {
                Mark(arm.Label);
                arm.Emit();
            }

            Mark(pair);
            plain();

            return true;
        }
    }
}
