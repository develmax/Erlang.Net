using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        private bool TryEmitCheckedConsEffectLoop(FunctionDefinition function, int functionInfo)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.List
                    {
                        Items: [Pattern.Variable head], Tail: Pattern.Variable tail
                    }, ..] patterns,
                    Body: Expr.Sequence { Items: [var effect, var continuation] }
                },
                    _
                ] || !DistinctBindings(head, tail) || ReadEntryListReturn(function.Clauses) is not { Input: 0 } empty
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            bool monitorLoop = patterns.Count == 1 && owner.ReceiveOptimizationEnabled
                && effect is Expr.Match
                {
                    Pattern: Pattern.Variable reference,
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.Monitor, DynamicRemote: false,
                        Arguments: [Expr.Literal { Value: Atom { Name: "process" } kind }, Expr.Variable monitored]
                    } monitor
                }
                && DistinctBindings(head, tail, reference) && head.Name == monitored.Name
                && owner.ResolvesErlangBif(monitor)
                && continuation is Expr.Receive
                {
                    Timeout: null, After: null, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom { Name: "DOWN" } }, Pattern.Variable messageReference,
                                Pattern.Literal { Value: Atom category }, Pattern.Variable sender,
                                Pattern.Variable { Name: VariableScopeNames.Wildcard } or Erlang.Pattern.Any
                            ]
                            }], Body: Expr.Call next
                        }]
                }
                && reference.Name == messageReference.Name && head.Name == sender.Name && category.Equals(kind)
                && IsLoopCall(next, [tail.Name]);
            bool sendLoop = patterns is [_, Pattern.Variable message] && DistinctBindings(head, tail, message)
                && effect is Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable destination, Right: Expr.Variable payload
                } && destination.Name == head.Name && payload.Name == message.Name
                && continuation is Expr.Call nextSend && IsLoopCall(nextSend, [tail.Name, message.Name]);
            if (!monitorLoop && !sendLoop)
            {
                return false;
            }

            bool proper = HasProperListEntry(
                function,
                0,
                followForwarding: true,
                followReceiveContinuations: true
            );
            int fallback = Label();
            owner.EmitNonemptyList(0, fallback);
            if (monitorLoop)
            {
                var match = (Expr.Match)effect;
                EmitMonitoredConsLoop((Expr.Call)match.Value, entry);
            }
            else
            {
                const int frame = 2;
                const int tailSlot = 0;
                const int messageSlot = 1;
                EmitFrameAllocation(function.Arity, frame);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    messageSlot
                );
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    tailSlot
                );
                var sendLocation = location;
                owner.EmitArithmeticLine(((Expr.Binary)effect).SourceLine, ref sendLocation);
                owner.instructions.WriteByte(Send);
                owner.MoveRegister(
                    YRegisterTag,
                    messageSlot,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    YRegisterTag,
                    tailSlot,
                    XRegisterTag,
                    0
                );
                owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
                owner.Operand(LabelTag, entry);
                owner.Operand(BeamWire.UnsignedTag, frame);
            }

            EmitEmptyListReturn(
                empty,
                fallback,
                functionInfo,
                proper
            );

            return true;

            bool IsLoopCall(Expr.Call call, string[] arguments) =>
                call is { Module: null, DynamicRemote: false } && call.Function == function.Name
                && call.Arguments.Count == arguments.Length
                && call.Arguments.Zip(arguments).All(pair => pair.First is Expr.Variable variable && variable.Name == pair.Second);
        }

        private void EmitMonitoredConsLoop(Expr.Call monitor, int entry)
        {
            const int frame = 4;
            const int reference = 0;
            const int marker = 1;
            const int tail = 2;
            const int target = 3;
            EmitFrameAllocation(1, frame);
            owner.EmitSlotKills([reference]);
            owner.EmitListParts(
                0,
                YRegisterTag,
                target,
                YRegisterTag,
                tail
            );
            owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            owner.MoveRegister(
                YRegisterTag,
                target,
                XRegisterTag,
                1
            );
            owner.EmitConstant(((Expr.Literal)monitor.Arguments[0]).Value, 0);
            owner.EmitCallLine(monitor, location);
            Call(ErlangModuleNames.Module, monitor.Function, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                reference
            );
            owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ReceiveMarkerUse, XRegisterTag, 0);

            int scan = Label();
            int retry = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                5,
                Term.A("DOWN"),
                retry
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTuplePart(0, 3, 0);
            owner.EmitAtomTest(2, "process", retry);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(reference, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, target);
            owner.Op(ReceiveMarkerClear, YRegisterTag, reference);
            owner.instructions.WriteByte(RemoveMessage);
            owner.MoveRegister(
                YRegisterTag,
                tail,
                XRegisterTag,
                0
            );
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, frame);
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
        }

        private bool TryEmitMonitoredReceive(Clause clause, int? guardFailure = null)
        {
            if (!owner.ReceiveOptimizationEnabled || !HasUnconditionalParameters(clause) || clause.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Literal { Value: Atom expected }, Value: Expr.Call setup } setupMatch,
                Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } reference,
                        Value: Expr.Call
                        {
                            Function: AutoImportNames.Monitor, Arguments: [
                        Expr.Literal { Value: Atom { Name: "process" } kind }, Expr.Literal { Value: Atom target }
                    ]
                        } monitor
                    },
                Expr.Receive
                    {
                        Timeout: null, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [
                        Pattern.Literal { Value: Atom { Name: "DOWN" } notification },
                        Pattern.Variable matched,
                        Pattern.Literal { Value: Atom messageKind },
                        Pattern.Variable { Name: VariableScopeNames.Wildcard },
                        Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    ]
                                }], Body: Expr.Literal result
                            }]
                    }
            ]
                }
                || matched.Name != reference.Name || !messageKind.Equals(kind)
                || clause.Patterns.OfType<Pattern.Variable>().Any(pattern => pattern.Name == reference.Name)
                || !owner.ResolvesErlangBif(monitor))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(pattern => pattern.Name).ToArray();
            if (ReadEntryCall(setup, parameters) is not { } preparation)
            {
                return false;
            }

            if (clause.Guard is not null)
            {
                if (guardFailure is not int failure || ReadEntryTypeGuard(clause, clause.Guard) is not { } test)
                {
                    return false;
                }

                owner.Op(test.Opcode, LabelTag, failure);
                owner.Operand(XRegisterTag, test.Register);
            }

            const int frame = 2;
            const int referenceSlot = 0;
            const int markerSlot = 1;
            int scan = Label();
            int retry = Label();
            int wait = Label();
            int mismatch = Label();

            EmitGeneralFrame(EntryCallLiveCount(preparation, parameters), slots: frame);
            EmitEntryCall(preparation);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected);
            owner.Op(ReceiveMarkerReserve, YRegisterTag, markerSlot);
            owner.EmitConstant(target, 1);
            owner.EmitConstant(kind, 0);
            var setupLocation = CallLocation(setup, location);
            owner.EmitCallLine(monitor, setupLocation);
            Call(ErlangModuleNames.Module, AutoImportNames.Monitor, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                referenceSlot
            );
            owner.Op(ReceiveMarkerBind, YRegisterTag, markerSlot);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ReceiveMarkerUse, XRegisterTag, 0);

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                retry,
                XRegisterTag,
                0,
                notification,
                5
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(messageKind);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(referenceSlot, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ReceiveMarkerClear, YRegisterTag, referenceSlot);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(frame);
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            Mark(mismatch);
            owner.EmitLine(setupMatch.SourceLine == 0 ? setupLocation
                : new BeamSourceLocation(setupMatch.PreprocessorFile, setupMatch.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
