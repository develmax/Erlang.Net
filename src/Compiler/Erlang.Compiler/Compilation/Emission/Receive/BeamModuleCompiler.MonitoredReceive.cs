using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StateTransition(
            Atom Tag,
            Expr.Call Handler,
            Atom? Reply,
            Expr.Binary? Send
        );

        private bool HasMonitorSeed(FunctionDefinition caller, Expr.Call site)
        {
            if (site.Arguments is not [Expr.Tuple { Items: [Expr.Variable token, Expr.Variable target] }, _])
            {
                return false;
            }

            // The closure must capture self from this scope. An arbitrary pair
            // or a second way to enter the loop needs the ordinary head checks.
            foreach (var clause in caller.Clauses)
            {
                if (clause.Body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable pid,
                            Value: Expr.Call
                            {
                                Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                                Function: AutoImportNames.Self, Arguments: []
                            } self
                        }, var continuation]
                    }
                    || pid.Name != target.Name || !owner.ResolvesErlangBif(self))
                {
                    continue;
                }

                foreach (var closure in LocalFunctionEntries.Walk(continuation).OfType<Expr.Fun>())
                {
                    if (closure is
                        {
                            SelfName: null, Clauses: [
                                {
                                    Patterns: [], Guard: null,
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                            Expr.Match
                                        {
                                            Pattern: Pattern.Variable reference,
                                            Value: Expr.Call
                                            {
                                                Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                                                Function: AutoImportNames.Monitor, Arguments: [_, Expr.Variable watched]
                                            } monitor
                                        }, var tail]
                                    }
                                }]
                        }
                        && ReferenceEquals(site, tail) && reference.Name == token.Name && watched.Name == pid.Name
                        && DistinctBindings(pid, reference) && owner.ResolvesErlangBif(monitor)
                        && LocalFunctionEntries.Walk(continuation).Count(expr => expr is Expr.Fun) == 1)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryEmitMonitoredStateLoop(FunctionDefinition function, Clause clause)
        {
            if (!owner.ReceiveOptimizationEnabled || !CanUseEntryTypeFacts()
                || clause.Patterns is not [AliasPattern alias, Pattern.Variable state]
                || !TryReadPatternAlias(alias, out var pair, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Variable reference, Pattern.Variable pid] }
                || !DistinctBindings(
                    pair,
                    state,
                    reference,
                    pid
                )
                || clause.Body is not Expr.Receive { Timeout: null, After: null, Clauses: var arms }
                || arms.Count < 4 || arms.Any(arm => arm.Guard is not null)
                || arms[0] is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable ignored, Pattern.Literal { Value: Atom reset }] }],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable saved, Expr.List { Tail: null, Items: [] }]
                    } clear
                }
                || !IsWildcard(ignored) && !DistinctBindings(
                    pair,
                    state,
                    reference,
                    pid,
                    ignored
                )
                || saved.Name != pair.Name || clear.Function != function.Name
                || arms[^1] is not
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                    Pattern.Literal { Value: Atom eventTag }, Pattern.Variable token, Pattern.Literal { Value: Atom kind },
                    Pattern.Variable target, Pattern.Variable reason]
                    }],
                    Body: Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Exit,
                        DynamicRemote: false, Arguments: [Expr.Variable detail]
                    } terminate
                }
                || token.Name != reference.Name || target.Name != pid.Name || detail.Name != reason.Name
                || !DistinctBindings(
                    pair,
                    state,
                    reference,
                    pid,
                    reason
                ) || !owner.ResolvesErlangBif(terminate)
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            var transitions = new List<StateTransition>();
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance) { clear };
            foreach (var arm in arms.Skip(1).SkipLast(1))
            {
                if (arm.Patterns is not [Pattern.Tuple
                    {
                        Items: [Pattern.Variable sender,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable input] }]
                    }]
                    || !DistinctBindings(
                        pair,
                        state,
                        reference,
                        pid,
                        sender,
                        input
                    )
                    || transitions.Any(transition => transition.Tag.Name == tag.Name))
                {
                    return false;
                }

                var tail = arm.Body;
                Expr.Binary? send = null;
                Atom? reply = null;
                Expr.Call? handler = null;
                if (tail is Expr.Sequence
                    {
                        Items: [Expr.Binary
                        {
                            Operator: ErlangOperators.Send,
                            Left: Expr.Variable recipient, Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Call query] }
                        } message,
                    var next]
                    } && recipient.Name == sender.Name)
                {
                    tail = next;
                    reply = result;
                    handler = query;
                    send = message;
                }

                if (tail is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable context, var value] } recur
                    || context.Name != pair.Name || recur.Function != function.Name
                    || reply is not null && (value is not Expr.Variable pass || pass.Name != state.Name))
                {
                    return false;
                }

                handler ??= value as Expr.Call;
                if (handler is null || !MatchesVariables(handler.Arguments, state, input) || !TryResolveOrdinaryCallTarget(handler, out _))
                {
                    return false;
                }

                transitions.Add(new StateTransition(
                    tag,
                    handler,
                    reply,
                    send
                ));
                edges.Add(recur);
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(function, 2, (caller, site) => edges.Contains(site)
                || (seeded = HasMonitorSeed(caller, site))) || !seeded)
            {
                return false;
            }
            const int frame = 4;
            const int pairSlot = 3;
            const int stateSlot = 2;
            const int refSlot = 1;
            const int pidSlot = 0;
            int loop = Label();
            int down = Label();
            int command = Label();
            var ordered = transitions.OrderBy(t => t.Tag, Comparer<Atom>.Create(CompareAtoms)).ToArray();
            var blocks = ordered.Reverse().Select(t => (Transition: t, Target: Label())).ToArray();
            int simple = Label();
            int skip = Label();
            int wait = Label();
            int destination = owner.LocalCallTarget(function.Name, 2, entry);
            EmitFrameAllocation(2, frame);
            SaveOutgoingX(1, stateSlot);
            SaveOutgoingX(0, pairSlot);
            SaveRequestField(0, 0, refSlot);
            SaveRequestField(0, 1, pidSlot);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                command,
                5,
                down,
                skip
            );
            Mark(down);
            for (int field = 0; field < 4; field++)
            {
                owner.EmitTuplePart(0, field, field + 1);
            }

            owner.EmitAtomTest(1, eventTag.Name, skip);
            owner.EmitAtomTest(3, kind.Name, skip);
            EmitReceiveCompare(
                2,
                refSlot,
                skip,
                true
            );
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 4);
            owner.EmitTypedRegister(pidSlot, PidTypeBits, registerTag: YRegisterTag);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(0, 4, 0);
            EmitBranchTail(terminate, frame, location);

            Mark(command);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(IsTuple, LabelTag, simple);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            EmitAtomMatrixSelection(2, skip, blocks.Reverse().Select(block => (block.Transition.Tag, block.Target)));
            foreach (var (transition, label) in blocks)
            {
                Mark(label);
                // Only the committed reply path may replace the monitor reference.
                if (transition.Reply is not null)
                {
                    SaveOutgoingX(1, refSlot);
                }

                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.instructions.WriteByte(RemoveMessage);
                if (transition.Reply is null)
                {
                    ReloadOutgoingY(stateSlot, 0);
                    EmitRangeTrim(pairSlot, 1);
                    EmitBranchCall(transition.Handler, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    EmitTailLocal(destination, 2, 1);
                    continue;
                }

                EmitRangeTrim(1, 3);
                ReloadOutgoingY(stateSlot - 1, 0);
                var at = EmitBranchCall(transition.Handler, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(transition.Reply);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(refSlot - 1, 0);
                EmitRangeTrim(1, 2);
                EmitMessageSource(transition.Send!, at);
                ReloadOutgoingY(stateSlot - 2, 1);
                ReloadOutgoingY(pairSlot - 2, 0);
                EmitTailLocal(destination, 2, 2);
            }

            Mark(simple);
            owner.EmitAtomTest(0, reset.Name, skip);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(Nil.Value, 1);
            ReloadOutgoingY(pairSlot, 0);
            EmitTailLocal(destination, 2, frame);
            EmitWaitEdges(loop, skip, wait);

            return true;
        }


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
