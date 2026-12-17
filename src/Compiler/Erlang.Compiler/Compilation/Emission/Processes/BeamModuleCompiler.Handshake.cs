using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProcessHandshake(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: { Count: > 0 } parameters,
                    Body: var body
                }] || !IndependentVariables(parameters) || parameters.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var inputs = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs))
            {
                return false;
            }

            if (body is Expr.Call
                {
                    Arguments: [Expr.Literal module, Expr.Literal name,
                    Expr.List { Items: [Expr.Call self, ..] items, Tail: null }]
                } launch
                && IsReceiverSelf(self) && MatchesVariables(items.Skip(1).ToArray(), inputs)
                && TryResolveOrdinaryCallTarget(launch, out _))
            {
                int count = inputs.Length;
                EmitOwnedRecordHeap(ConsHeapWords * (count + 1), count);
                EmitReceiverSelf(count);
                int? tail = null;
                for (int i = count - 1; i >= 0; i--)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, i), tail, i);
                    tail = i;
                }
                EmitBranchCons(() => owner.Operand(XRegisterTag, count), 0, 2);
                owner.EmitConstant(name.Value, 1);
                owner.EmitConstant(module.Value, 0);
                EmitPreparedTail(launch, location);

                return true;
            }
            if (body is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call run },
                    Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable required, Erlang.Pattern.Variable result] }],
                                Body: Expr.Tuple { Items: [Expr.Variable sender, Expr.Variable value] }
                            }]
                    }]
                }
                && DistinctBindings([.. inputs, bound, result]) && MatchesVariables(run.Arguments, inputs)
                && required.Name == bound.Name && sender.Name == bound.Name && result.Name == value.Name
                && TryResolveOrdinaryCallTarget(run, out _))
            {
                int scan = Label();
                int next = Label();
                int wait = Label();
                EmitFrameAllocation(inputs.Length, 1);
                EmitFrameInitialization(0, 1);
                EmitBranchCall(run, location);
                SaveOutgoingX(0, 0);
                Mark(scan);
                owner.Op(LoopReceive, LabelTag, wait);
                owner.Operand(XRegisterTag, 0);
                EmitTupleArityGuard(0, 2, next);
                owner.EmitTuplePart(0, 0, 1);
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.Operand(XRegisterTag, 1);
                if (CanUseEntryTypeFacts() && run.Module is null && !owner.IsDeclaredNative((run.Function, inputs.Length))
                    && localFunctions.TryGetValue((run.Function, inputs.Length), out var producer)
                    && producer.Clauses.All(row => row.Body is Expr.Call
                    { Function: AutoImportNames.Spawn, Arguments.Count: 3 } spawn && owner.ResolvesErlangBif(spawn)))
                {
                    owner.EmitTypedRegister(0, PidTypeBits, registerTag: YRegisterTag);
                }
                else
                {
                    owner.Operand(YRegisterTag, 0);
                }
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Mark(next);
                owner.Op(LoopReceiveEnd, LabelTag, scan);
                Mark(wait);
                owner.Op(Wait, LabelTag, scan);

                return true;
            }
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Call { Arguments: [Expr.Literal option, Expr.Literal flag] } set,
                    Expr.Match { Pattern: Erlang.Pattern.Variable response, Value: Expr.Call operation },
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Send, Left: Expr.Variable recipient, Right: Expr.Tuple
                        { Items: [Expr.Call from, Expr.Variable payload] }
                    } send,
                    Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 0 } loop]
                }
                || !DistinctBindings([.. inputs, response]) || !MatchesVariables(operation.Arguments, inputs.Skip(1).ToArray())
                || recipient.Name != inputs[0].Name || !IsReceiverSelf(from) || payload.Name != response.Name
                || !(TryResolveOrdinaryCallTarget(set, out _) || set.Function == AutoImportNames.ProcessFlag && owner.ResolvesErlangBif(set))
                || !TryResolveOrdinaryCallTarget(operation, out _) || !entries.TryGetValue((loop.Function, 0), out int entry))
            {
                return false;
            }

            EmitBranchFrame(inputs.Length, 0);
            owner.EmitConstant(flag.Value, 1);
            owner.EmitConstant(option.Value, 0);
            var at = EmitBranchCall(set, location);
            for (int i = 0; i < inputs.Length - 1; i++)
            {
                ReloadOutgoingY(i, inputs.Length - 2 - i);
            }
            if (inputs.Length > 1)
            {
                EmitRangeTrim(inputs.Length - 1, 1);
            }

            at = EmitBranchCall(operation, at);
            EmitOwnedRecordHeap(3, 1);
            EmitReceiverSelf(1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            EmitTailLocal(owner.LocalCallTarget(loop.Function, 0, entry), 0, 0);

            return true;
        }

        private bool TryEmitCaughtListFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable acc], Body: Expr.Variable returned },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Tail: Erlang.Pattern.Variable rest, Items: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom expected }, Erlang.Pattern.Variable item] }]
                    }, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Catch { Operand: Expr.Call prepare } },
                            Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call check }, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom failed },
                                    Erlang.Pattern.Variable reason]
                                }], Body: Expr.Sequence
                                {
                                    Items: [Expr.Call
                                    {
                                        Arguments: [
                                        Expr.Literal text, Expr.List { Items: [Expr.Variable original, Expr.Variable detail], Tail: null }]
                                    } report,
                                        Expr.Call { Module: null, DynamicRemote: false } skip]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable kept], Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Variable next, Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable previous }]
                                } append
                            }]
                        }]
                    }
                }]
                || !IsEmptyListPattern(empty) || IsWildcard(acc) || acc.Name != returned.Name
                || !DistinctBindings(
                    rest,
                    item,
                    state,
                    converted,
                    reason
                ) || !DistinctBindings(
                    rest,
                    item,
                    state,
                    converted,
                    kept
                )
                || !MatchesVariables(prepare.Arguments, item) || !MatchesVariables(check.Arguments, converted)
                || original.Name != item.Name || detail.Name != reason.Name || !MatchesVariables(skip.Arguments, rest, state)
                || next.Name != rest.Name || value.Name != kept.Name || previous.Name != state.Name
                || append.Function != function.Name || skip.Function != function.Name
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || new[] { prepare, check, report }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int first = Label();
            int second = Label();
            int keep = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitCatchTagTest(2, expected.Name, failure);
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(3, 4);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            SaveRequestField(2, 1, 0);
            EnterCatch(4, first);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(prepare, location);
            EndCatch(4, first);
            EnterCatch(3, second);
            at = EmitBranchCall(check, at);
            EndCatch(3, second);
            owner.EmitCatchTagTest(0, failed.Name, keep);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            EmitRangeTrim(2, 3);
            owner.EmitConstant(text.Value, 0);
            EmitBranchCall(report, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, 3);
            Mark(keep);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitWithSavedTail(0, 2, 1);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, 5);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}
