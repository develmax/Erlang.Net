using AstPattern = Erlang.Pattern;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private bool ReceiveOptimizationEnabled => sourceModule?.DisableReceiveOptimization != true
        && sourceModule?.DisableModuleOptimization != true;

    private sealed partial class GeneralEmitter
    {
        private void EmitTwoArities(
            int shortWidth,
            int shortLabel,
            int longWidth,
            int longLabel,
            int failure,
            int source = 0
        )
        {
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(source, TupleTypeBits);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, shortWidth);
            owner.Operand(LabelTag, shortLabel);
            owner.Operand(BeamWire.UnsignedTag, longWidth);
            owner.Operand(LabelTag, longLabel);
        }

        private void EmitWaitEdges(int loop, int skip, int wait)
        {
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            Mark(wait);
            owner.Op(Wait, LabelTag, loop);
        }

        private void EmitReceiveCompare(
            int input,
            int slot,
            int next,
            bool reference
        )
        {
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, input);
            if (reference)
            {
                owner.EmitTypedRegister(slot, ReferenceTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, slot);
            }
        }

        private bool TryEmitCheckedWait(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable recipient], Body: Expr.Sequence
                    {
                        Items: [
                Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Literal message } send,
                Expr.Call { Arguments: [Expr.Variable input] } call,
                Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple
                                    {
                                        Items: [Pattern.Literal { Value: Atom tag }, var ignored,
                        Pattern.Literal { Value: Atom kind }, Pattern.Variable matched, var reason]
                                    }], Body: Expr.Literal answer
                                }]
                        }]
                    }
                }
                || !IsWildcard(ignored) || !IsWildcard(reason) || recipient.Name == VariableScopeNames.Wildcard
                || target.Name != recipient.Name || input.Name != recipient.Name || matched.Name != recipient.Name
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            int loop = Label();
            int next = Label();
            int wait = Label();
            EmitBranchFrame(1, 0);
            owner.EmitConstant(message.Value, 1);
            EmitMessageSource(send, location);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(call, new BeamSourceLocation(location.File, send.SourceLine));
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                next,
                XRegisterTag,
                0,
                tag,
                5
            );
            owner.EmitTuplePart(0, 2, 1);
            owner.EmitTuplePart(0, 3, 0);
            owner.EmitAtomTest(1, kind.Name, next);
            EmitReceiveCompare(
                0,
                0,
                next,
                false
            );
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(answer.Value, 0);
            owner.EmitFrameReturn(1);
            EmitWaitEdges(loop, next, wait);

            return true;
        }

        private bool ProvesMonitorReference(Expr.Call call)
        {
            if (call is not { DynamicRemote: false, Module: null }
                || !localFunctions.TryGetValue((call.Function, 1), out var callee) || owner.IsDeclaredNative((call.Function, 1))
                || callee.Clauses is not [{ Body: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Monitor, Arguments.Count: 2 } monitor }])
            {
                return false;
            }

            return owner.ResolvesErlangBif(monitor);
        }

        private bool TryEmitCorrelatedWait(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable arg], Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match { Pattern: Pattern.Variable reference, Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments: [] } fresh },
                Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom expected }, Pattern.Variable value] },
                            Value: Expr.Match
                            {
                                Pattern: Pattern.Variable saved, Value: Expr.Call
                                {
                                    Arguments: [Expr.Tuple
                                    {
                                        Items: [
                        Expr.Literal prefix, Expr.Variable input, Expr.Variable token, Expr.Call bif]
                                    }]
                                } start
                            }
                        } check,
                Expr.Match { Pattern: Pattern.Variable marker, Value: Expr.Call { Arguments: [Expr.Variable selected] } monitor },
                Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom success }, Pattern.Variable key] }], Body: Expr.Variable result },
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom failure }, Pattern.Variable id,
                        Pattern.Literal { Value: Atom kind }, var ignored, Pattern.Variable detail]
                                }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom error }, Expr.Variable reason] }
                            }]
                        }]
                    }
                }
                || !DistinctBindings(
                    arg,
                    reference,
                    saved,
                    value,
                    marker,
                    detail
                ) || !IsWildcard(ignored)
                || input.Name != arg.Name || token.Name != reference.Name || key.Name != reference.Name
                || selected.Name != value.Name || result.Name != saved.Name || id.Name != marker.Name || reason.Name != detail.Name
                || !owner.ResolvesErlangBif(fresh) || !IsImmediateBif(bif) || !TryResolveOrdinaryCallTarget(start, out _)
                || !TryResolveOrdinaryCallTarget(monitor, out _))
            {
                return false;
            }

            int loop = Label();
            int pending = Label();
            int matched = Label();
            int next = Label();
            int wait = Label();
            int bad = Label();
            EmitBranchFrame(1, 2);
            Call(fresh.Module, fresh.Function, 0);
            EmitOwnedRecordHeap(5, 1);
            EmitNullaryValue(bif, 1);
            owner.EmitTupleHeader(XRegisterTag, 4, 1);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(start, location);
            SaveOutgoingX(0, 1);
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                0,
                expected,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(monitor, at);
            SaveOutgoingX(0, 0);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, next);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                matched,
                5,
                pending,
                next
            );
            Mark(pending);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 3);
            owner.EmitAtomTest(1, failure.Name, next);
            owner.EmitAtomTest(3, kind.Name, next);
            EmitReceiveCompare(
                2,
                0,
                next,
                ProvesMonitorReference(monitor)
            );
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 4, 0);
            owner.instructions.WriteByte(RemoveMessage);
            EmitResultWrapper(error, XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(matched);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(1, success.Name, next);
            EmitReceiveCompare(
                0,
                2,
                next,
                true
            );
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(3);
            EmitWaitEdges(loop, next, wait);
            EmitResultFailure(
                bad,
                new BeamSourceLocation(location.File, check.SourceLine),
                BadMatch,
                0
            );

            return true;
        }

        private bool TryEmitFreshReferenceReceive(
            Expr.Call producer,
            AstPattern.Variable reference,
            Expr.Sequence continuation,
            IReadOnlyList<AstPattern> parameters
        )
        {
            if (!owner.ReceiveOptimizationEnabled
                || producer is not { Function: AutoImportNames.MakeRef, Arguments: [], DynamicRemote: false }
                || !owner.ResolvesErlangBif(producer)
                || reference.Name == VariableScopeNames.Wildcard
                || variables.ContainsKey(reference.Name)
                || continuation.Items[^1] is not Expr.Receive
                {
                    Timeout: null,
                    After: null,
                    Clauses: [{ Guard: null, Patterns: [var pattern], Body: Expr.Variable or Expr.Literal }]
                } receive
                || !MatchesFreshReference(pattern, reference.Name)
                || ReadFreshReceiveBindingBoundary(continuation, reference.Name, parameters) is not int bindAt)
            {
                return false;
            }

            if (continuation.Items is [Expr.Binary { Operator: ErlangOperators.Send } directSend, Expr.Receive]
                && TryEmitFreshReferenceRegisterSend(
                    producer,
                    reference.Name,
                    directSend,
                    receive
                ))
            {
                return true;
            }

            if (TryEmitFreshReferenceMaterializedSend(producer, reference.Name, continuation))
            {
                return true;
            }

            int marker = Slot();
            owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            Expression(producer);

            // OTP inserts the bind at the end of the successful definition block.
            // Only checked non-branching setup can run before the bind in this route.
            bool bindImmediately = bindAt == 0 && continuation.Items[0] is not Expr.Binary { Operator: ErlangOperators.Send };
            if (bindImmediately)
            {
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
            }

            int referenceSlot = Save();
            variables.Add(reference.Name, referenceSlot);
            for (int index = 0; index + 1 < continuation.Items.Count; index++)
            {
                Expr item = continuation.Items[index];
                if (!bindImmediately && index == bindAt)
                {
                    if (item is Expr.Binary { Operator: ErlangOperators.Send } send)
                    {
                        EmitSend(send, EmitBinding);
                        continue;
                    }

                    EmitBinding();
                }

                DiscardSequenceItem(
                    continuation.Items,
                    index,
                    null,
                    reuseCallSlots: true
                );
                RememberRecordAccesses(item);
            }

            if (!bindImmediately && bindAt == continuation.Items.Count - 1)
            {
                EmitBinding();
            }

            EmitReceive(receive, terminal: true, freshReferenceSlot: referenceSlot);

            return true;

            void EmitBinding()
            {
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(YRegisterTag, referenceSlot);
            }
        }

        private bool TryEmitProjectedReply(FunctionDefinition function, int failure)
        {
            if (!owner.ReceiveOptimizationEnabled || function.Arity == 0
                || function.Clauses is not [
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable reference,
                            Value: Expr.Call { Function: AutoImportNames.MakeRef, Arguments: [], DynamicRemote: false } fresh
                        },
                    Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Literal { Value: Atom }, Right: Expr.Tuple request } send,
                    Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } reply],
                                    Body: Expr.Variable result
                                }]
                        }]
                    }
                } clause]
                || !owner.ResolvesErlangBif(fresh) || clause.Patterns.Any(p => p is not AstPattern.Variable)
                || !DistinctBindings([.. clause.Patterns.Cast<AstPattern.Variable>(), reference])
                || !LocalFunctionEntries.Walk(request).OfType<Expr.Variable>().Any(v => v.Name == reference.Name))
            {
                return false;
            }

            var guard = ReadEntryTypeGuard(clause, clause.Guard);
            if (clause.Guard is not null && guard is null)
            {
                return false;
            }

            // reserve_yregs assigns incoming values before the marker. All inputs
            // must die in the request so the first slot can hold the reference.
            int arity = function.Arity;
            var saved = clause.Patterns.Cast<AstPattern.Variable>()
                .Select((input, index) => (input.Name, Slot: arity - index))
                .ToDictionary(p => p.Name, p => p.Slot, StringComparer.Ordinal);
            if (saved.ContainsKey(result.Name) || result.Name == reference.Name
                || saved.Keys.Except(LocalFunctionEntries.Walk(request).OfType<Expr.Variable>().Select(v => v.Name)).Any())
            {
                return false;
            }

            // Project the tested fields together. A fresh payload binding is the
            // only field we may sink past marker_clear and still read from X0.
            int payload = -1;
            int token = -1;
            var tests = new List<(int Index, Atom? Literal)>();
            for (int index = 1; index < reply.Items.Count; index++)
            {
                switch (reply.Items[index])
                {
                    case Pattern.Literal { Value: Atom literal }:
                        tests.Add((index, literal));
                        break;
                    case Pattern.Variable key when key.Name == reference.Name && token < 0:
                        token = index;
                        tests.Add((index, null));
                        break;
                    case Pattern.Variable value when value.Name == result.Name && payload < 0:
                        payload = index;
                        break;
                    default:
                        return false;
                }
            }

            if (token < 0 || payload < 0 || tests.Count >= FirstReservedXRegister
                || ReadFreshSend(reference.Name, send, saved) is not { } plan || plan.Construction.Loads.Count != 0)
            {
                return false;
            }

            if (guard is { } check)
            {
                owner.Op(check.Opcode, LabelTag, failure);
                owner.Operand(XRegisterTag, check.Register);
            }

            EmitFrameAllocation(arity, arity + 1);
            for (int slot = 1; slot <= arity; slot++)
            {
                SaveOutgoingX(arity - slot, slot);
            }

            EmitFreshRequest(
                fresh,
                plan,
                0,
                () =>
            {
                owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                SaveOutgoingX(0, arity);
                EmitFrameInitialization(0, arity);
            }
            );
            EmitMessageSource(send, location);
            int loop = Label();
            int next = Label();
            int wait = Label();
            owner.Op(ReceiveMarkerUse, YRegisterTag, arity);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                next,
                XRegisterTag,
                0,
                tag,
                reply.Items.Count
            );
            for (int i = 0; i < tests.Count; i++)
            {
                owner.EmitTuplePart(0, tests[i].Index, i + 1);
            }

            for (int i = 0; i < tests.Count; i++)
            {
                if (tests[i].Literal is { } atom)
                {
                    owner.EmitAtomTest(i + 1, atom.Name, next);
                }
                else
                {
                    EmitReceiveCompare(
                        i + 1,
                        arity,
                        next,
                        true
                    );
                }
            }

            owner.Op(ReceiveMarkerClear, YRegisterTag, arity);
            owner.EmitTuplePart(0, payload, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(arity + 1);
            EmitWaitEdges(loop, next, wait);

            return true;
        }

        private (CallArgumentConstructions Construction, bool NeedsSelf)? ReadFreshSend(
            string reference,
            Expr.Binary send,
            IReadOnlyDictionary<string, int> saved
        )
        {
            if (send.Right is not Expr.Tuple)
            {
                return null;
            }

            // This operand is a temporary for the construction planner and cannot be a source binding.
            const string selfOperand = "\0receive_self";
            bool needsSelf = false;
            Expr? destination = RegisterOperand(send.Left);
            Expr? message = RegisterOperand(send.Right);
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal) { [reference] = 0 };
            if (needsSelf)
            {
                inputs.Add(selfOperand, 1);
            }

            if (destination is not (Expr.Variable or Expr.Literal) || message is null
                || ReadCallArgumentConstructions(
                    [destination, message],
                    result: -1,
                    saved: saved,
                    inputs: inputs,
                    preserveX0: true
                ) is not { } construction)
            {
                return null;
            }

            return (construction, needsSelf);

            Expr? RegisterOperand(Expr value)
            {
                if (value is Expr.Call { Function: AutoImportNames.Self, Arguments: [], DynamicRemote: false } self
                    && owner.ResolvesErlangBif(self))
                {
                    needsSelf = true;

                    return new Expr.Variable(selfOperand);
                }

                if (value is Expr.Tuple nested)
                {
                    var fields = new List<Expr>(nested.Items.Count);
                    foreach (Expr item in nested.Items)
                    {
                        if (RegisterOperand(item) is not { } field)
                        {
                            return null;
                        }

                        fields.Add(field);
                    }

                    return nested with { Items = fields };
                }

                return value is Expr.Literal or Expr.Variable ? value : null;
            }
        }

        private void EmitFreshRequest(
            Expr.Call producer,
            (CallArgumentConstructions Construction, bool NeedsSelf) plan,
            int marker,
            Action bind
        )
        {
            var construction = plan.Construction;
            owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            // The planner has resolved erlang:make_ref/0. OTP call_line omits
            // the source position for this nonthrowing BIF, but not for send.
            Call(producer.Module, producer.Function, 0);
            owner.Op(TestHeap, BeamWire.UnsignedTag, construction.Constructions.Sum(item => item.HeapWords));
            owner.Operand(BeamWire.UnsignedTag, 1);
            if (plan.NeedsSelf)
            {
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
                owner.Operand(XRegisterTag, 1);
            }

            EmitCallArgumentConstructions(
                construction,
                -1,
                heapChecked: true,
                afterConstruction: bind
            );
        }

        private bool TryEmitFreshReferenceRegisterSend(
            Expr.Call producer,
            string reference,
            Expr.Binary send,
            Expr.Receive receive
        )
        {
            if (ReadFreshSend(reference, send, variables) is not { } plan)
            {
                return false;
            }

            HashSet<string> readBindings = ReadFreshReceiveBindings(receive);
            var retainedSlots = variables.Where(binding => readBindings.Contains(binding.Key))
                .Select(binding => binding.Value).ToHashSet();
            int[] deadSlots = variables.Values.Distinct().Where(slot => !retainedSlots.Contains(slot)).ToArray();
            var finalSources = plan.Construction.Loads.Select(load => load.Source).ToHashSet();

            int marker = Slot();
            int referenceSlot = deadSlots.Where(slot => !finalSources.Contains(slot)).DefaultIfEmpty(marker).Max();
            EmitFreshRequest(
                producer,
                plan,
                marker,
                BindAndKeepReference
            );
            foreach (int slot in deadSlots.Where(finalSources.Contains))
            {
                owner.InitStackSlot(slot);
            }

            var sendLocation = location;
            owner.EmitArithmeticLine(send.SourceLine, ref sendLocation);
            owner.instructions.WriteByte(Send);

            foreach (string discarded in variables.Keys.Where(name => !readBindings.Contains(name)).ToArray())
            {
                variables.Remove(discarded);
            }

            variables.Add(reference, referenceSlot);
            EmitReceive(receive, terminal: true, freshReferenceSlot: referenceSlot);

            return true;

            void BindAndKeepReference()
            {
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    referenceSlot
                );

                if (referenceSlot != marker)
                {
                    owner.InitStackSlot(marker);
                }

                foreach (int slot in deadSlots.Where(slot => slot != referenceSlot && !finalSources.Contains(slot)))
                {
                    owner.InitStackSlot(slot);
                }
            }
        }

        private static HashSet<string> ReadFreshReceiveBindings(Expr.Receive receive)
        {
            var matched = receive.Clauses[0];
            var readBindings = new HashSet<string>(StringComparer.Ordinal);
            if (matched.Patterns[0] is AstPattern.Tuple tuple)
            {
                readBindings.UnionWith(tuple.Items.OfType<AstPattern.Variable>().Select(pattern => pattern.Name));
            }
            else if (matched.Patterns[0] is AstPattern.Variable pattern)
            {
                readBindings.Add(pattern.Name);
            }

            if (matched.Body is Expr.Variable returned)
            {
                readBindings.Add(returned.Name);
            }

            return readBindings;
        }

        private static bool MatchesFreshReference(AstPattern pattern, string reference) => pattern switch
        {
            AstPattern.Variable variable => variable.Name == reference,
            AstPattern.Tuple tuple => tuple.Items.Any(item => item is AstPattern.Variable field && field.Name == reference)
                && tuple.Items.All(item => item is AstPattern.Variable or AstPattern.Literal or AstPattern.Any),
            _ => false
        };

        private int? ReadFreshReceiveBindingBoundary(
            Expr.Sequence continuation,
            string reference,
            IReadOnlyList<AstPattern> parameters
        )
        {
            var bound = new HashSet<string>(variables.Keys, StringComparer.Ordinal) { reference };
            bound.UnionWith(parameters.OfType<AstPattern.Variable>().Select(parameter => parameter.Name));
            int boundary = 0;
            for (int index = 0; index + 1 < continuation.Items.Count; index++)
            {
                Expr item = continuation.Items[index];
                if (item is Expr.Match { Pattern: AstPattern.Variable binding, Value: var value })
                {
                    // An existing binding performs a match and can fail before the receive.
                    if (binding.Name == VariableScopeNames.Wildcard || !bound.Add(binding.Name))
                    {
                        return null;
                    }

                    if (IsFreshReceiveValue(value))
                    {
                        if (boundary == index)
                        {
                            boundary++;
                        }

                        continue;
                    }

                    if (!IsFreshReceiveCall(value))
                    {
                        return null;
                    }

                    continue;
                }

                if (item is Expr.Binary { Operator: ErlangOperators.Send } send
                    ? !IsFreshReceiveValue(send.Left) || !IsFreshReceiveValue(send.Right)
                    : !IsFreshReceiveCall(item))
                {
                    return null;
                }
            }

            return boundary;
        }

        private static bool IsFreshReceiveCall(Expr expression) =>
            expression is Expr.Call { DynamicRemote: false } call && call.Arguments.All(IsFreshReceiveTerm);

        private bool IsFreshReceiveValue(Expr expression) => expression switch
        {
            Expr.Call { Function: AutoImportNames.Self, Arguments: [], DynamicRemote: false } self =>
                owner.ResolvesErlangBif(self),
            Expr.Tuple tuple => tuple.Items.All(IsFreshReceiveValue),
            _ => IsFreshReceiveTerm(expression)
        };

        private static bool IsFreshReceiveTerm(Expr expression) => expression switch
        {
            Expr.Literal or Expr.Variable => true,
            Expr.Tuple tuple => tuple.Items.All(IsFreshReceiveTerm),
            _ => false
        };

        private void EmitSend(Expr.Binary send, Action? beforeSend = null)
        {
            int sendOperandBase = nextSlot;
            int[] operands = Values([send.Left, send.Right], null);
            Load(operands[0]);
            Load(operands[1], 1);
            var sendLocation = location;
            owner.EmitArithmeticLine(send.SourceLine, ref sendLocation);
            beforeSend?.Invoke();
            owner.instructions.WriteByte(Send);
            ReleaseOperandSlots(sendOperandBase);
        }
    }
}
