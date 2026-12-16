using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAcquisitionDispatch(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable parent, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b,
                        Erlang.Pattern.Variable limit, Erlang.Pattern.Variable flag, Erlang.Pattern.Variable option, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [] } before,
                            Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable x, Expr.Variable y, Expr.List
                                {
                                    Tail: null,
                                    Items: [.., Expr.Tuple { Items: [var key, Expr.Variable input] }]
                                } options, Expr.Variable timeout]
                            } acquire,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                        Erlang.Pattern.Variable resource]
                                }], Body: Expr.Sequence
                                {
                                    Items: [
                                            var inspect, Expr.Call { Arguments: [var payload, Expr.Variable socket, Expr.Variable name] } send,
                                            Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable receiver,
                                        Right: Expr.Tuple { Items: [var code, Expr.Call identity] }
                                    } notify,
                                            Expr.Call { Arguments: [var record, Expr.Variable bound, var initial] } run, Expr.Call release]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable reason],
                                Body: Expr.Binary
                                {
                                    Operator: ErlangOperators.Send, Left: Expr.Variable target,
                                    Right: Expr.Tuple { Items: [Expr.Variable failed, Expr.Call self] }
                                } reject
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    parent,
                    a,
                    b,
                    limit,
                    flag,
                    option,
                    context,
                    resource
                )
                || !DistinctBindings(
                    parent,
                    a,
                    b,
                    limit,
                    flag,
                    option,
                    context,
                    reason
                )
                || x.Name != a.Name || y.Name != b.Name || timeout.Name != limit.Name || input.Name != option.Name
                || !TryResolveOrdinaryCallTarget(before, out _) || !TryResolveOrdinaryCallTarget(acquire, out _)
                || !TryFoldSourceConstant(key, out var optionTag)
                || ReadColumnList(inspect, 1, 4) is not { } print || !MatchesVariables(
                    print.Values,
                    context,
                    a,
                    b,
                    flag
                )
                || !TryResolveOrdinaryCallTarget(send, out _) || !TryFoldSourceConstant(payload, out var message)
                || socket.Name != resource.Name || name.Name != context.Name || !TryFoldSourceConstant(code, out var accepted)
                || receiver.Name != parent.Name || !IsReceiverSelf(identity) || !IsReceiverSelf(self)
                || target.Name != parent.Name || failed.Name != reason.Name
                || !TryResolveOrdinaryCallTarget(run, out _) || bound.Name != resource.Name || !TryFoldSourceConstant(initial, out var seed)
                || !TryResolveOrdinaryCallTarget(release, out _) || !MatchesVariables(release.Arguments, resource)
                || ReadProviderTuple(record) is not { Items: var fields } || fields.Count < 2)
            {
                return false;
            }

            var prefix = new Term[options.Items.Count - 1];
            for (int i = 0; i < prefix.Length; ++i)
            {
                if (!TryFoldSourceConstant(options.Items[i], out var field))
                {
                    return false;
                }
                prefix[i] = field;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [context.Name] = 4, [flag.Name] = 0 };
            var operands = new List<Action>();
            foreach (var field in fields)
            {
                if (field is Expr.Variable variable && slots.TryGetValue(variable.Name, out int slot))
                {
                    operands.Add(() => owner.Operand(YRegisterTag, slot));
                }
                else if (TryFoldSourceConstant(field, out var term))
                {
                    operands.Add(() => owner.LiteralOperand(term));
                }
                else
                {
                    return false;
                }
            }
            if (!slots.Keys.All(name => fields.OfType<Expr.Variable>().Any(variable => variable.Name == name)))
            {
                return false;
            }

            int fail = Label();
            EmitBranchFrame(7, 0);
            var at = EmitBranchCall(before, location);
            EmitOwnedRecordHeap(3 + 2 * options.Items.Count, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(optionTag);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, prefix.Length == 0 ? 2 : 0);
            for (int i = prefix.Length - 1; i >= 0; --i)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix[i]), 0, i == 0 ? 2 : 0);
            }
            ReloadOutgoingY(3, 3);
            ReloadOutgoingY(4, 1);
            owner.EmitSlotKills([1, 3]);
            ReloadOutgoingY(5, 0);
            at = EmitBranchCall(acquire, at);
            SaveOutgoingX(0, 3);
            owner.EmitRecordTest(
                fail,
                XRegisterTag,
                0,
                tag,
                2
            );
            EmitOwnedRecordHeap(2 * print.Values.Count, 0);
            int? tail = null;
            foreach (int slot in new[] { 2, 4, 5, 0 })
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), tail, slot == 0 ? 1 : 0);
                tail = 0;
            }
            owner.EmitSlotKills([4, 5]);
            owner.EmitConstant(print.Prefix[0], 0);
            at = EmitBranchCall(print.Call, at);
            EmitSavedTupleField(
                YRegisterTag,
                3,
                1,
                5
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(5, 1);
            owner.EmitSlotKills([3]);
            owner.EmitConstant(message, 0);
            at = EmitBranchCall(send, at);
            EmitOwnedRecordHeap(3, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(accepted);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(6, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                6
            );
            EmitRangeTrim(2, 5);
            EmitMessageSource(notify, at);
            EmitOwnedRecordHeap(1 + operands.Count, 0);
            owner.EmitTupleHeader(XRegisterTag, operands.Count);
            foreach (var emit in operands)
            {
                emit();
            }
            owner.EmitConstant(seed, 2);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                3,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 1);
            at = EmitBranchCall(run, location);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(release, 1, at);
            Mark(fail);
            EmitOwnedRecordHeap(3, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(6, 0);
            EmitMessageSource(reject, location);
            owner.EmitFrameReturn(7);

            return true;
        }
    }
}
