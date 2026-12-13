using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedExit(
            int Width,
            Atom Tag,
            string Subject,
            Expr.Call Terminate
        );

        private TaggedExit? ReadTaggedExit(Clause clause, HashSet<string> bound)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable subject, .., Erlang.Pattern.Variable reason
                    ]
                    } tuple],
                    Body: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Exit } terminate
                } || tuple.Items.Skip(2).SkipLast(1).Any(item => !IsEffectWildcard(item))
                || IsWildcard(reason) || bound.Contains(reason.Name) || !bound.Contains(subject.Name)
                || !MatchesVariables(terminate.Arguments, reason) || !owner.ResolvesErlangBif(terminate))
            {
                return null;
            }

            return new(
                tuple.Items.Count,
                tag,
                subject.Name,
                terminate with { Module = ErlangModuleNames.Module }
            );
        }

        private void EmitTaggedExit(
            TaggedExit exit,
            int fail,
            int slot,
            int type,
            int frame,
            bool knownWidth,
            bool clearMarker = false
        )
        {
            int compared = knownWidth ? 2 : 1;
            if (knownWidth)
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, compared);
                owner.EmitAtomTest(1, exit.Tag.Name, fail);
            }
            else
            {
                EmitDetailRecordTest(
                    0,
                    exit.Width,
                    exit.Tag,
                    fail
                );
                owner.EmitTuplePart(0, 1, compared);
            }

            owner.Op(ExactEqualTest, LabelTag, fail);
            owner.Operand(XRegisterTag, compared);
            owner.EmitTypedRegister(slot, type, registerTag: YRegisterTag);
            if (clearMarker)
            {
                owner.Op(ReceiveMarkerClear, YRegisterTag, slot);
            }

            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(0, exit.Width - 1, 0);
            EmitBranchTail(exit.Terminate, frame, location);
        }

        private sealed record SpawnTicket(
            Atom Key,
            Erlang.Pattern.Variable Argument,
            Erlang.Pattern.Variable Constant,
            Erlang.Pattern.Variable Parent,
            Erlang.Pattern.Variable Reference,
            Expr.Fun Closure,
            Expr.Call Spawn,
            Expr.Call Target,
            Atom Tag,
            Atom Success,
            (Expr.Call Monitor, Term Category, TaggedExit Exit, Expr.Call Cancel, Term Options)? Watch
        );

        private SpawnTicket? ReadSpawnTicket(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable input, Erlang.Pattern.Variable constant
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable parent, Value: Expr.Call current },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable token,
                            Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments: [] } fresh
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable child,
                            Value: Expr.Call
                            {
                                Function: AutoImportNames.Spawn or AutoImportNames.SpawnLink, DynamicRemote: false,
                                Arguments: [Expr.Fun
                                {
                                    SelfName: null, Clauses: [
                                    { Guard: null, Patterns: [], Body: Expr.Call { Module: null, DynamicRemote: false } target }
                                ]
                                } closure]
                            } spawn
                        },
                        ..,
                        Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable received
                                ]
                                }], Body: var completion
                            }, ..
                        ]
                        } receive
                    ]
                    } sequence
                } || !DistinctBindings(
                    input,
                    constant,
                    parent,
                    token,
                    child
                )
                || !IsReceiverSelf(current) || !owner.ResolvesErlangBif(fresh) || !owner.ResolvesErlangBif(spawn)
                || !HasOrdinaryClosedTryTarget(target) || received.Name != token.Name
                || !MatchesVariables(
                    target.Arguments,
                    parent,
                    token,
                    input,
                    constant
                ))
            {
                return null;
            }

            (Expr.Call, Term, TaggedExit, Expr.Call, Term)? watch = null;
            if (sequence.Items.Count == 5 && receive.Clauses.Count == 2)
            {
                if (sequence.Items[3] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable handle,
                        Value: Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.Monitor, Arguments: [Expr.Literal kind, Expr.Variable observed]
                        } monitor
                    } || !DistinctBindings(
                        input,
                        constant,
                        parent,
                        token,
                        child,
                        handle
                    )
                    || observed.Name != child.Name || !owner.ResolvesErlangBif(monitor)
                    || ReadTaggedExit(receive.Clauses[1], [input.Name, constant.Name, parent.Name, token.Name, child.Name, handle.Name])
                        is not { } exit || exit.Subject != handle.Name
                    || completion is not Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.Demonitor, Arguments: [Expr.Variable linked, var options]
                        } cancel, var reply
                    ]
                    } || linked.Name != handle.Name || !owner.ResolvesErlangBif(cancel)
                    || !AttributeLiteral.TryNormalizeConstant(options, out var setting))
                {
                    return null;
                }

                completion = reply;
                watch = (monitor, kind.Value, exit, cancel, setting);
            }
            else if (sequence.Items.Count != 4 || receive.Clauses.Count != 1)
            {
                return null;
            }

            if (completion is not Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable pid] } || pid.Name != child.Name)
            {
                return null;
            }

            return new(
                key,
                input,
                constant,
                parent,
                token,
                closure,
                spawn,
                target,
                tag,
                success,
                watch
            );
        }

        private bool TryEmitSpawnTickets(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [var first, var last]
                || ReadSpawnTicket(first) is not { } firstPlan || ReadSpawnTicket(last) is not { } lastPlan
                || firstPlan.Key.Equals(lastPlan.Key) || owner.ReadStructuralEntryAtoms((function.Name, function.Arity), 0) is not { } keys
                || !keys.SetEquals([firstPlan.Key, lastPlan.Key])
                || owner.ReadStructuralEntryAtoms((function.Name, function.Arity), 2) is not { Count: 1 } constants)
            {
                return false;
            }

            int second = Label();
            owner.EmitAtomTest(0, firstPlan.Key.Name, second);
            EmitSpawnTicket(firstPlan, constants.Single());
            Mark(second);
            EmitSpawnTicket(lastPlan, constants.Single());

            return true;
        }

        private void EmitSpawnTicket(SpawnTicket ticket, Atom constant)
        {
            bool monitored = ticket.Watch is not null;
            int size = monitored ? 4 : 3;
            int token = size - 1;
            int caller = size - 2;
            int marker = monitored ? caller : 0;
            EmitFrameAllocation(2, size);
            if (monitored)
            {
                EmitFrameInitialization(0, caller);
            }

            SaveOutgoingX(1, token);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(YRegisterTag, caller);
            if (!monitored)
            {
                owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            }

            Call(ErlangModuleNames.Module, AutoImportNames.MakeRef, 0);
            EmitSpawnEnvironment(
                ticket,
                constant,
                token,
                caller
            );
            if (!monitored)
            {
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
            }

            SaveOutgoingX(0, token);
            EmitFrameInitialization(monitored ? caller : 0, token);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(ticket.Spawn with { Module = ErlangModuleNames.Module }, location);
            if (monitored)
            {
                owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            }

            SaveOutgoingX(0, 1);
            if (ticket.Watch is { } observed)
            {
                owner.EmitOrderedTailMoves([(1, 0)], [(0, observed.Category)]);
                at = EmitBranchCall(observed.Monitor with { Module = ErlangModuleNames.Module }, at);
                SaveOutgoingX(0, 0);
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.Op(ReceiveMarkerUse, YRegisterTag, token);
            }

            int scan = Label();
            int retry = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            if (ticket.Watch is { } watch)
            {
                // The first arm uses the pre-spawn token and the second the
                // monitor. Messages sent before monitor creation must survive.
                int acknowledged = Label();
                int down = Label();
                owner.EmitTupleArityDispatch(retry, [(2, acknowledged), (watch.Exit.Width, down)]);
                Mark(down);
                EmitTaggedExit(
                    watch.Exit,
                    retry,
                    0,
                    ReferenceTypeBits,
                    size,
                    knownWidth: true,
                    clearMarker: true
                );
                Mark(acknowledged);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitAtomTest(1, ticket.Tag.Name, retry);
                EmitReceiveCompare(
                    0,
                    token,
                    retry,
                    reference: true
                );
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(watch.Options, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    token
                );
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    caller
                );
                EmitRangeTrim(caller, 2);
                ReloadOutgoingY(1, 0);
                EmitBranchCall(watch.Cancel with { Module = ErlangModuleNames.Module }, at);
                Return(1, 0, 2);
            }
            else
            {
                EmitDetailRecordTest(
                    0,
                    2,
                    ticket.Tag,
                    retry
                );
                owner.EmitTuplePart(0, 1, 0);
                EmitReceiveCompare(
                    0,
                    token,
                    retry,
                    reference: true
                );
                Return(token, 1, size);
            }

            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            void Return(int handle, int process, int frame)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.Op(ReceiveMarkerClear, YRegisterTag, handle);
                if (!monitored)
                {
                    owner.instructions.WriteByte(RemoveMessage);
                }

                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(ticket.Success);
                owner.Operand(YRegisterTag, process);
                owner.EmitFrameReturn(frame);
            }
        }

        private void EmitSpawnEnvironment(
            SpawnTicket ticket,
            Atom constant,
            int argumentSlot,
            int parentSlot
        )
        {
            var previous = variables;
            var order = entryCaptureOrder;
            try
            {
                variables = new(StringComparer.Ordinal)
                {
                    [ticket.Argument.Name] = argumentSlot,
                    [ticket.Parent.Name] = parentSlot
                };
                entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    [ticket.Argument.Name] = 0,
                    [ticket.Constant.Name] = 1,
                    [ticket.Parent.Name] = 2,
                    [ticket.Reference.Name] = 3
                };
                owner.EmitClosureAllocation(entryCaptureOrder.Count, 1, 1);
                EmitGeneralClosure(
                    ticket.Closure,
                    heapChecked: true,
                    destination: 1,
                    captureConstants: new Dictionary<string, Term> { [ticket.Constant.Name] = constant },
                    captureRegisters: new Dictionary<string, int> { [ticket.Reference.Name] = 0 }
                );
                // Keep every capture in the environment. Only the unshadowed
                // body of this immediate zero-argument spawn can use its literal.
                var lifted = owner.closures[^1];
                var definition = lifted.General!;
                var arguments = ticket.Target.Arguments.Select(argument =>
                    argument is Expr.Variable variable && variable.Name == ticket.Constant.Name
                        ? new Expr.Literal(constant)
                        : argument).ToArray();
                var body = ticket.Target with { Arguments = arguments };
                var clause = definition.Clauses.Single() with { Body = body };
                owner.closures[^1] = lifted with
                {
                    General = definition with { Clauses = [clause] },
                    ForwardDefinitionOrder = true
                };
            }
            finally
            {
                variables = previous;
                entryCaptureOrder = order;
            }
        }
    }
}
