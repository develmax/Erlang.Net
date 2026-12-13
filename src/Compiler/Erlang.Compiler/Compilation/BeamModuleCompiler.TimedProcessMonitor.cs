using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private const int DispatchScratch = 0;
        private const int DispatchMonitor = 1;
        private const int DispatchPeer = 2;
        private const int DispatchFrame = 3;

        private sealed record MonitorForward(
            EntryCall Producer,
            EntryCall Monitor,
            Expr.Call Tail
        );

        private sealed record CorrelatedBranch(
            Atom Key,
            int PayloadWidth,
            int ExtraLabels,
            bool ConsumesMonitor,
            Action<int[]> Emit
        );

        private sealed record CorrelatedDispatch(
            int ExitWidth,
            Atom ExitTag,
            Atom ResultTag,
            Atom Envelope,
            CorrelatedBranch[] Branches
        );

        private bool TryEmitCorrelatedDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !owner.ReceiveOptimizationEnabled || !CanUseEntryTypeFacts()
                || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (ReadMonitorForward(function) is { } forward
                && localFunctions.TryGetValue((forward.Tail.Function, 2), out var target)
                && ReadCorrelatedDispatch(target) is not null)
            {
                // beam_ssa_recv:pu_is_ref_used counts demonitor/2 as a use.
                // It consumes the marker internally, so the mixed receive must
                // continue scanning from the original mailbox position.
                const int value = 0;
                const int marker = 1;
                const int frame = 2;
                EmitGeneralFrame(EntryCallLiveCount(forward.Producer, ReadNames(function.Clauses[0])), slots: frame);
                EmitEntryCall(forward.Producer);
                owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    value
                );
                EmitEntryCall(forward.Monitor, CallLocation(forward.Producer.Call, location));
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
                owner.EmitOrderedTailMoves([(1, 0)], [], [(0, value)]);
                EmitPreparedFrameTail(
                    new EntryCall(
                        forward.Tail,
                        null,
                        [],
                        []
                    ),
                    location,
                    frame
                );

                return true;
            }

            if (function.Clauses is not [{ Body: Expr.Receive }] || ReadCorrelatedDispatch(function) is not { } dispatch)
            {
                return false;
            }

            EmitCorrelatedDispatch(dispatch);

            return true;
        }

        private static string[] ReadNames(Clause clause) =>
            clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();

        private MonitorForward? ReadMonitorForward(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call producer },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable reference,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Monitor,
                                Arguments: [Expr.Literal { Value: Atom }, Expr.Variable monitored]
                            } monitor
                        },
                            Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable peer, Expr.Variable token]
                        } tail
                        ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(result, reference)
                || monitored.Name != result.Name || peer.Name != result.Name || token.Name != reference.Name
                || !owner.ResolvesErlangBif(monitor) || !entries.ContainsKey((tail.Function, 2)))
            {
                return null;
            }

            string[] names = ReadNames(clause);
            if (names.Contains(result.Name) || names.Contains(reference.Name)
                || ReadEntryCall(producer, names) is not { } first
                || ReadEntryCall(monitor, [monitored.Name]) is not { Module: ErlangModuleNames.Module } reserve)
            {
                return null;
            }

            return new MonitorForward(first, reserve, tail);
        }

        private CorrelatedDispatch? ReadCorrelatedDispatch(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (function.Arity != 2 || owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable peer, Pattern.Variable reference],
                    Body: Expr.Receive { Timeout: null, After: null, Clauses: var arms }
                }
                ]
                || !DistinctBindings(peer, reference))
            {
                return null;
            }

            int width = 0;
            Atom? exit = null;
            Atom? result = null;
            Atom? envelope = null;
            var branches = new Dictionary<Atom, CorrelatedBranch>();
            var callers = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (Clause arm in arms)
            {
                if (arm is not { Guard: null, Patterns: [Pattern.Tuple tuple] } || !HasTupleTag(tuple, out Atom tag))
                {
                    return null;
                }

                if (tuple.Items.Count > 3 && exit is null
                    && tuple.Items[1] is Pattern.Variable bound && bound.Name == reference.Name
                    && tuple.Items.Skip(2).SkipLast(1).All(item => item is Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    && tuple.Items[^1] is Pattern.Variable last && DistinctBindings(peer, reference, last)
                    && arm.Body is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable returned] }
                    && returned.Name == last.Name)
                {
                    width = tuple.Items.Count;
                    exit = tag;
                    result = wrapper;
                    continue;
                }

                if (tuple.Items is not
                    [
                        _, Pattern.Variable sender,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, var payload] }
                    ]
                    || sender.Name != peer.Name || envelope is not null && !envelope.Equals(tag)
                    || arm.Body is not Expr.Sequence sequence
                    || ReadCorrelatedBranch(
                        key,
                        payload,
                        sequence,
                        peer,
                        reference,
                        function.Name,
                        callers
                    ) is not { } branch || !branches.TryAdd(key, branch))
                {
                    return null;
                }

                envelope = tag;
            }

            if (exit is null || result is null || envelope is null || branches.Count < 2
                || !branches.Values.Any(branch => branch.ConsumesMonitor))
            {
                return null;
            }

            // The typed reference comparison is valid only when every entry
            // either creates the monitor or forwards the unchanged reference.
            bool initialized = false;
            foreach (FunctionDefinition caller in localFunctions.Values)
            {
                foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(caller.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk))
                {
                    if (expression is Expr.FunctionReference address && (address.Name, address.Arity) == signature)
                    {
                        return null;
                    }

                    if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                        || (call.Function, call.Arguments.Count) != signature || callers.Contains(call))
                    {
                        continue;
                    }

                    if (owner.IsDeclaredNative((caller.Name, caller.Arity))
                        || ReadMonitorForward(caller) is not { } forward || !ReferenceEquals(forward.Tail, call))
                    {
                        return null;
                    }

                    initialized = true;
                }
            }

            return initialized ? new CorrelatedDispatch(
                width,
                exit,
                result,
                envelope,
                branches.Values.OrderByDescending(branch => branch.Key, MapExpressionKeyOrder).ToArray()
            ) : null;
        }

        private void EmitCorrelatedDispatch(CorrelatedDispatch plan)
        {
            int scan = Label();
            int terminal = Label();
            int grouped = Label();
            var branches = plan.Branches.Select(branch => (
                Arm: branch,
                Target: Label(),
                Nested: Enumerable.Range(0, branch.ExtraLabels).Select(_ => Label()).ToArray()
            )).ToArray();
            int retry = Label();
            int wait = Label();

            EmitGeneralFrame(2, initializedByMoves: 2, slots: DispatchFrame);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                DispatchMonitor
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                DispatchPeer
            );
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(retry, [(3, grouped), (plan.ExitWidth, terminal)]);

            // Deferring the final field until after the tests keeps the
            // received tuple as the only live X root across the heap check.
            Mark(terminal);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, plan.ExitTag.Name, retry);
            EmitReceiveCompare(
                2,
                DispatchMonitor,
                retry,
                reference: true
            );
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(ReceiveMarkerClear, YRegisterTag, DispatchMonitor);
            owner.EmitTuplePart(0, plan.ExitWidth - 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(plan.ResultTag.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(DispatchFrame);

            // Each inner tag owns a disjoint branch. Only test the repeated
            // sender after its payload pattern succeeds. All failures retry.
            Mark(grouped);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomTest(1, plan.Envelope.Name, retry);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                retry
            );
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitAritySelect(1, branches.Length, retry);
            foreach (var (arm, target, _) in branches.Reverse())
            {
                owner.LiteralOperand(arm.Key);
                owner.Operand(LabelTag, target);
            }

            foreach (var (arm, target, nested) in branches)
            {
                Mark(target);
                if (arm.PayloadWidth > 0)
                {
                    EmitTupleShapeTest(
                        XRegisterTag,
                        0,
                        arm.PayloadWidth,
                        retry
                    );
                }

                EmitReceiveCompare(
                    2,
                    DispatchPeer,
                    retry,
                    reference: false
                );
                arm.Emit(nested);
            }

            EmitWaitEdges(scan, retry, wait);
        }

        private CorrelatedBranch? ReadCorrelatedBranch(
            Atom key,
            Pattern payload,
            Expr.Sequence body,
            Pattern.Variable peer,
            Pattern.Variable reference,
            string loop,
            HashSet<Expr.Call> callers
        )
        {
            if (body.Items is
                [
                    Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.Demonitor,
                    Arguments: [Expr.Variable token, var options]
                } release,
                    var continuation
                ] && token.Name == reference.Name && owner.ResolvesErlangBif(release)
                && AttributeLiteral.TryNormalizeConstant(options, out Term optionList))
            {
                return ReadReleasedDispatch(
                    key,
                    payload,
                    peer,
                    reference,
                    release,
                    optionList,
                    continuation
                );
            }

            if (payload is not Pattern.Variable input || !DistinctBindings(peer, reference, input)
                || body.Items is not [.., Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable destination, Expr.Variable forwarded]
                } repeat] || repeat.Function != loop || destination.Name != peer.Name || forwarded.Name != reference.Name)
            {
                return null;
            }

            callers.Add(repeat);
            if (body.Items is
                [
                Expr.Receive
                {
                    Timeout: null, After: null, Clauses:
                    [
                        {
                            Guard: null,
                            Patterns: [Pattern.Variable bound],
                            Body: Expr.Sequence { Items: [Expr.Binary send, Expr.Literal] }
                        }
                    ]
                },
                _
                ]
                && bound.Name == input.Name && ReadReply(send, null, DispatchPeer - 1) is { } ack)
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    3,
                    false,
                    labels =>
                    {
                        SavePayload(DispatchScratch);
                        int scan = labels[0];
                        int retry = labels[1];
                        int wait = labels[2];
                        Mark(scan);
                        owner.Op(LoopReceive, LabelTag, wait);
                        owner.Operand(XRegisterTag, 0);
                        EmitReceiveCompare(
                            0,
                            DispatchScratch,
                            retry,
                            reference: false
                        );
                        owner.Op(TestHeap, BeamWire.UnsignedTag, ack.Constructions.Sum(item => item.HeapWords));
                        owner.Operand(BeamWire.UnsignedTag, ack.Live);
                        owner.instructions.WriteByte(RemoveMessage);
                        EmitCallArgumentConstructions(
                            ack,
                            -1,
                            heapChecked: true,
                            afterConstruction: () => EmitRangeTrim(1, DispatchFrame - 1)
                        );
                        EmitMessageSource(send, location);
                        Repeat(1);
                        EmitWaitEdges(scan, retry, wait);
                    }
                );
            }

            if (body.Items is
                [
                    Expr.Match { Pattern: Pattern.Variable output, Value: Expr.Call invoke },
                    Expr.Binary response,
                    _
                ]
                && DistinctBindings(
                    peer,
                    reference,
                    input,
                    output
                )
                && ReadEntryCall(invoke, [input.Name]) is { } producer
                && ReadReply(response, output.Name, DispatchPeer) is { } reply)
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    0,
                    false,
                    _ =>
                    {
                        owner.instructions.WriteByte(RemoveMessage);
                        EmitEntryCall(producer);
                        EmitCallArgumentConstructions(reply, -1);
                        EmitMessageSource(response, CallLocation(invoke, location));
                        Repeat(0);
                    }
                );
            }

            return null;

            CallArgumentConstructions? ReadReply(Expr.Binary operation, string? result, int slot)
            {
                if (operation is not { Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Tuple tuple }
                    || target.Name != peer.Name)
                {
                    return null;
                }

                var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
                if (result is not null)
                {
                    inputs.Add(result, 0);
                }

                return ReadCallArgumentConstructions(
                    [target, tuple],
                    -1,
                    new Dictionary<string, int>(StringComparer.Ordinal) { [peer.Name] = slot },
                    inputs: inputs,
                    isSelf: IsReceiverSelf
                );
            }

            void Repeat(int trimmed)
            {
                owner.EmitOrderedTailMoves([], [], [(0, DispatchPeer - trimmed), (1, DispatchMonitor - trimmed)]);
                EmitPreparedFrameTail(
                    new EntryCall(
                        repeat,
                        null,
                        [],
                        []
                    ),
                    location,
                    DispatchFrame - trimmed
                );
            }
        }

        private void SavePayload(int slot)
        {
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                slot
            );
            owner.instructions.WriteByte(RemoveMessage);
        }

        private CorrelatedBranch? ReadReleasedDispatch(
            Atom key,
            Pattern payload,
            Pattern.Variable peer,
            Pattern.Variable reference,
            Expr.Call release,
            Term options,
            Expr continuation
        )
        {
            if (payload is Pattern.Variable input && DistinctBindings(input, peer, reference)
                && continuation is Expr.Case
                {
                    Value: Expr.Variable value,
                    Clauses:
                    [
                    { Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Call call },
                    { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable returned }
                    ]
                }
                && value.Name == input.Name
                && fallback.Name == VariableScopeNames.Wildcard && returned.Name == value.Name
                && HasTupleTag(tuple, out Atom tag)
                && tuple.Items.Count > 1 && tuple.Items.Count < FirstReservedXRegister
                && tuple.Items.Skip(1).All(item => item is Erlang.Pattern.Variable)
                && DistinctBindings([peer, reference, input, .. tuple.Items.Skip(1).Cast<Pattern.Variable>()])
                && tuple.Items.Count == call.Arguments.Count + 1
                && call.Arguments.OfType<Expr.Variable>().Select(argument => argument.Name)
                    .SequenceEqual(tuple.Items.Skip(1).Cast<Pattern.Variable>().Select(item => item.Name))
                && TryResolveOrdinaryCallTarget(call, out string? module)
                && (module is null || !IsTrappingTailBif(module, call.Function, call.Arguments.Count)))
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    1,
                    true,
                    labels =>
                    {
                        Release();
                        owner.EmitRecordTest(
                            labels[0],
                            YRegisterTag,
                            DispatchPeer,
                            tag,
                            tuple.Items.Count
                        );
                        for (int field = 0; field < call.Arguments.Count; field++)
                        {
                            owner.EmitTuplePart(
                                DispatchPeer,
                                field + 1,
                                field,
                                YRegisterTag
                            );
                        }

                        Tail(call, module);
                        Mark(labels[0]);
                        owner.MoveToX0(YRegisterTag, DispatchPeer);
                        owner.EmitFrameReturn(DispatchFrame);
                    }
                );
            }

            if (payload is not Pattern.Tuple fields || fields.Items.Count != DispatchFrame
                || !fields.Items.All(item => item is Erlang.Pattern.Variable)
                || !DistinctBindings([peer, reference, .. fields.Items.Cast<Pattern.Variable>()])
                || continuation is not Expr.Call { Arguments: [Expr.Call { DynamicRemote: false, Module: not null } inner, Expr.List] } outer
                || !TryResolveOrdinaryCallTarget(outer, out string? target, allowControlTransfer: true)
                || target is not null && IsTrappingTailBif(target, outer.Function, outer.Arguments.Count))
            {
                return null;
            }

            string[] names = fields.Items.Cast<Pattern.Variable>().Select(variable => variable.Name).ToArray();
            if (!inner.Arguments.OfType<Expr.Variable>().Select(argument => argument.Name).SequenceEqual(names)
                || inner.Arguments.Count != names.Length)
            {
                return null;
            }

            // The peer and reference are dead after demonitor. Assign fields
            // to those free slots, consuming the source on its final read.
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            var loads = new List<(int Destination, int Source)>();
            for (int index = 0; index < names.Length; index++)
            {
                int slot = index == names.Length - 1 ? DispatchPeer : DispatchMonitor - index;
                saved.Add(names[index], slot);
                loads.Add((index, slot));
            }

            if (ReadCallArgumentConstructions(outer.Arguments, 0, saved) is not { } arguments)
            {
                return null;
            }

            return new CorrelatedBranch(
                key,
                fields.Items.Count,
                0,
                true,
                _ =>
                {
                    Release();
                    foreach (var (field, slot) in loads)
                    {
                        owner.Op(GetTupleElement, YRegisterTag, DispatchPeer);
                        owner.Operand(BeamWire.UnsignedTag, field);
                        owner.Operand(YRegisterTag, slot);
                    }

                    owner.EmitOrderedTailMoves([], [], loads);
                    owner.EmitCallLine(inner, CallLocation(release, location));
                    Call(inner.Module, inner.Function, inner.Arguments.Count);
                    EmitCallArgumentConstructions(arguments, 0);
                    EmitPreparedFrameTail(
                        new EntryCall(
                            outer,
                            target,
                            [],
                            []
                        ),
                        CallLocation(inner, location),
                        DispatchFrame
                    );
                }
            );

            void Release()
            {
                SavePayload(DispatchPeer);
                owner.EmitConstant(options, 1);
                owner.MoveToX0(YRegisterTag, DispatchMonitor);
                owner.EmitCallLine(release, location);
                Call(ErlangModuleNames.Module, release.Function, release.Arguments.Count);
                owner.Op(ReceiveMarkerClear, YRegisterTag, DispatchMonitor);
            }

            void Tail(Expr.Call tail, string? remote)
            {
                EmitPreparedFrameTail(
                    new EntryCall(
                        tail,
                        remote,
                        [],
                        []
                    ),
                    CallLocation(release, location),
                    DispatchFrame
                );
            }
        }

        private bool TryEmitTimedProcessMonitor(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Variable immediateTarget, Erlang.Pattern.Variable immediateTimeout],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable immediateTest, Right: Expr.Literal { Value: Integer equality } },
                    Body: Expr.Sequence direct
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable target, Erlang.Pattern.Variable timeout],
                    Body: Expr.Sequence monitored
                }
                ]
                || !DistinctBindings(immediateTarget, immediateTimeout) || !DistinctBindings(target, timeout)
                || immediateTest.Name != immediateTimeout.Name
                || ReadEffects(direct) is not
                [
                    Expr.Call
                {
                    Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                    Arguments: [Expr.Variable directTarget, var directArgument]
                } stopDirect,
                    Expr.Literal directResult
                ]
                || directTarget.Name != immediateTarget.Name
                || !AttributeLiteral.TryNormalizeConstant(directArgument, out Term directOption)
                || ReadEffects(monitored) is not
                [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable reference,
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.Monitor, DynamicRemote: false,
                        Arguments: [Expr.Literal { Value: Atom { Name: "process" } category }, Expr.Variable monitorTarget]
                    } monitor
                },
                    Expr.Call
                {
                    Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                    Arguments: [Expr.Variable stopTarget, var stopArgument]
                } stop,
                    Expr.Receive
                {
                    Clauses:
                        [
                        {
                            Guard: null,
                            Patterns:
                                [
                                    Erlang.Pattern.Tuple
                                {
                                    Items:
                                        [
                                            Erlang.Pattern.Literal { Value: Atom { Name: "DOWN" } notification },
                                            Erlang.Pattern.Variable matchedReference,
                                            Erlang.Pattern.Literal { Value: Atom messageCategory },
                                            Erlang.Pattern.Variable matchedTarget,
                                            Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }
                                        ]
                                }
                                ],
                            Body: var receivedBody
                        }
                        ],
                    Timeout: Expr.Variable delay, After: Expr.Sequence expired
                }
                ]
                || !DistinctBindings(target, timeout, reference) || target.Name != monitorTarget.Name
                || target.Name != stopTarget.Name || target.Name != matchedTarget.Name || reference.Name != matchedReference.Name
                || !ReadResult(receivedBody, out Term received)
                || !category.Equals(messageCategory) || timeout.Name != delay.Name
                || !owner.ResolvesErlangBif(monitor)
                || !AttributeLiteral.TryNormalizeConstant(stopArgument, out Term stopOption)
                || ReadEffects(expired) is not
                [
                    Expr.Call
                {
                    Function: AutoImportNames.Demonitor, DynamicRemote: false,
                    Arguments: [Expr.Variable discardReference, var discardOptions]
                } cleanup,
                    var expirationResult
                ]
                || !AttributeLiteral.TryNormalizeConstant(expirationResult, out Term expiration)
                || discardReference.Name != reference.Name || !owner.ResolvesErlangBif(cleanup)
                || !AttributeLiteral.TryNormalizeConstant(discardOptions, out Term cleanupOptions)
                || !HasGuardedProcessEntry(function))
            {
                return false;
            }

            const int referenceSlot = 0;
            const int timeoutSlot = 1;
            const int targetSlot = 2;
            const int frame = 3;
            int fallback = Label();
            int scan = Label();
            int skip = Label();
            int wait = Label();

            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(equality);
            EmitFrameAllocation(1, 0);
            owner.EmitConstant(directOption, 1);
            owner.EmitCallLine(stopDirect, location);
            owner.EmitStaticRemoteCall(stopDirect);
            owner.EmitConstant(directResult.Value, 0);
            owner.EmitFrameReturn(0);

            Mark(fallback);
            EmitFrameAllocation(2, frame);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                timeoutSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                targetSlot
            );
            owner.Op(ReceiveMarkerReserve, YRegisterTag, referenceSlot);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(category, 0);
            owner.EmitCallLine(monitor, location);
            Call(ErlangModuleNames.Module, monitor.Function, 2);
            owner.Op(ReceiveMarkerBind, YRegisterTag, referenceSlot);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                referenceSlot
            );
            owner.MoveRegister(
                YRegisterTag,
                targetSlot,
                XRegisterTag,
                0
            );
            owner.EmitConstant(stopOption, 1);
            var previous = CallLocation(monitor, location);
            owner.EmitCallLine(stop, previous);
            owner.EmitStaticRemoteCall(stop);
            owner.Op(ReceiveMarkerUse, YRegisterTag, referenceSlot);

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                5,
                notification,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTuplePart(0, 3, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(messageCategory);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(referenceSlot, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(targetSlot, PidTypeBits, registerTag: YRegisterTag);
            owner.Op(ReceiveMarkerClear, YRegisterTag, referenceSlot);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(received, 0);
            owner.EmitFrameReturn(frame);

            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.Operand(YRegisterTag, timeoutSlot);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(cleanupOptions, 1);
            owner.MoveRegister(
                YRegisterTag,
                referenceSlot,
                YRegisterTag,
                targetSlot
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(cleanup, CallLocation(stop, previous));
            Call(ErlangModuleNames.Module, cleanup.Function, 2);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.EmitConstant(expiration, 0);
            owner.EmitFrameReturn(1);

            return true;

            static bool ReadResult(Expr body, out Term value)
            {
                Expr result = body is Expr.Sequence sequence
                    && sequence.Items.Take(sequence.Items.Count - 1).All(item => item is Expr.Literal)
                    ? sequence.Items[^1] : body;

                return AttributeLiteral.TryNormalizeConstant(result, out value);
            }

            static Expr[] ReadEffects(Expr.Sequence sequence) =>
                [.. sequence.Items.SkipLast(1).Where(item => item is not Expr.Literal), sequence.Items[^1]];
        }

        private bool HasGuardedProcessEntry(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
                call.Arguments[0] is Expr.Variable forwarded
                && caller.Clauses.Any(clause => IsGuardedTail(clause.Body, call, forwarded.Name))
            );

        private bool IsGuardedTail(Expr body, Expr.Call tail, string name)
        {
            Expr value = body is Expr.Sequence sequence && sequence.Items.Take(sequence.Items.Count - 1).All(item => item is Expr.Literal)
                ? sequence.Items[^1] : body;

            return value is Expr.Case decision && decision.Clauses.Any(branch =>
                ReferenceEquals(branch.Body, tail) && branch.Patterns is [Erlang.Pattern.Variable parameter] && parameter.Name == name
                && branch.Guard is Expr.Call { Function: AutoImportNames.IsPid, Arguments: [Expr.Variable tested] } test
                && tested.Name == name && owner.ResolvesErlangBif(test));
        }
    }
}
