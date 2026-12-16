using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record ClosedCatchListJoin(
        int Allocation,
        int InitializersEnd,
        int Projection,
        bool SpillBeforeProjection,
        int Constructor,
        int Join,
        int CallSetup,
        int CallEnd,
        int Test,
        int Cold,
        int End,
        BeamOperand Input,
        IReadOnlyDictionary<int, int> HeadRegisters
    );

    private byte[]? TrimClosedCatchListJoins(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(CatchEnd)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, stackOperands) = decoded;
        using var output = new MemoryStream();
        BeamProjectionFlow? flow = null;
        int copied = 0;
        int start = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int entry = start;
            start = end + 1;
            for (int closed = entry + 1; closed + 24 < end; closed++)
            {
                if (body[closed].Definition.Opcode != CatchEnd
                    || PlanClosedCatchListJoin(
                        body,
                        entry,
                        end,
                        closed,
                        flow ??= new BeamProjectionFlow(body)
                    ) is not { } plan)
                {
                    continue;
                }

                output.Write(code.Span[copied..body[plan.Allocation].Offset]);
                Write(Allocate, (BeamWire.UnsignedTag, 2), (BeamWire.UnsignedTag, (int)body[plan.Allocation].Operands[^1].Value));
                WriteFrameInitialization(output, [0, 1]);
                int index = plan.InitializersEnd;
                int enter = closed - 1;
                while (body[enter].Definition.Opcode != CatchEnter)
                {
                    enter--;
                }

                // Catch overwrites its tag. An entry spill into that home is dead
                // when the entire prefix and the frameless result ignore it.
                BeamOperand handler = body[enter].Operands[0];
                if (index < enter && IsMove(body[index], X(0), handler)
                    && !Enumerable.Range(index + 1, enter - index - 1).Any(at => body[at].Operands.Any(operand =>
                        SameProjectionRegister(operand, handler))))
                {
                    index++;
                }

                // The field checked by the preceding tuple match can feed the
                // surviving slot directly. X0 is reloaded before the call.
                int capture = enter - 1;
                bool canForward = capture > plan.InitializersEnd && body[capture] is { Definition.Opcode: Move, Operands: [var source, var destination] }
                    && source == X(0) && destination == plan.Input
                    && body[capture - 1] is { Definition.Opcode: GetTupleElement, Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null }, _, var result] } && result == source;
                if (canForward)
                {
                    int inputLoad = enter + 1;
                    while (inputLoad < closed && body[inputLoad] is
                        { Definition.Opcode: Move, Operands: [var value, { Kind: BeamOperandParameters.X, Value.IsOne: true }] }
                        && IsFrameCopyLiteral(value))
                    {
                        inputLoad++;
                    }

                    canForward = IsMove(body[inputLoad], plan.Input, X(0));
                }

                int tupleTest = plan.Projection - 1;
                int prefixEnd = plan.SpillBeforeProjection ? tupleTest - 1 : tupleTest;
                while (index < prefixEnd)
                {
                    if (canForward && index == capture - 1)
                    {
                        var operands = body[index].Operands;
                        Write(
                            GetTupleElement,
                            (XRegisterTag, (int)operands[0].Value),
                            (BeamWire.UnsignedTag, (int)operands[1].Value),
                            (YRegisterTag, 0)
                        );
                        index += 2;
                    }
                    else
                    {
                        CopyMapped(index++, plan);
                    }
                }

                var testedTuple = body[tupleTest].Operands;
                Write(
                    IsTaggedTuple,
                    (LabelTag, (int)testedTuple[0].Value),
                    (XRegisterTag, 0),
                    (BeamWire.UnsignedTag, (int)testedTuple[2].Value),
                    (AtomTag, (int)testedTuple[3].Value)
                );
                var projection = body[plan.Projection].Operands;
                int nilTest = plan.Constructor - 2;
                Write(
                    GetTupleElement,
                    (XRegisterTag, 0),
                    (BeamWire.UnsignedTag, (int)projection[1].Value),
                    (XRegisterTag, 0)
                );
                int headRegister = 1;
                for (int testIndex = plan.Projection + 1; testIndex < nilTest; testIndex += 2)
                {
                    Write(IsNonemptyList, (LabelTag, (int)body[testIndex].Operands[0].Value), (XRegisterTag, 0));
                    Write(
                        GetList,
                        (XRegisterTag, 0),
                        (XRegisterTag, headRegister++),
                        (XRegisterTag, 0)
                    );
                }

                Write(IsNil, (LabelTag, (int)body[nilTest].Operands[0].Value), (XRegisterTag, 0));
                Write(TestHeap, (BeamWire.UnsignedTag, (int)body[plan.Constructor - 1].Operands[0].Value), (BeamWire.UnsignedTag, headRegister));

                int constructorEnd = body[plan.Constructor + 1].Offset;
                int from = body[plan.Constructor].Offset;
                for (int operand = FirstStackOperandAtOrAfter(stackOperands, from);
                    operand < stackOperands.Count && stackOperands[operand].Start < constructorEnd;
                    operand++)
                {
                    var (offset, next, slot) = stackOperands[operand];
                    output.Write(code.Span[from..offset]);
                    BeamCompactWriter.Write(output, XRegisterTag, plan.HeadRegisters[slot]);
                    from = next;
                }

                output.Write(code.Span[from..constructorEnd]);
                Write(Move, (XRegisterTag, 0), (YRegisterTag, 1));
                Copy(plan.Constructor + 1);
                Copy(plan.Constructor + 2);
                output.WriteByte(Move);
                WriteTupleJoinOperand(output, body[plan.Join - 1].Operands[0]);
                BeamCompactWriter.Write(output, YRegisterTag, 1);
                Copy(plan.Join);
                Write(Move, (YRegisterTag, 0), (XRegisterTag, 0));
                Write(TrimFrame, (BeamWire.UnsignedTag, 1), (BeamWire.UnsignedTag, 1));
                output.Write(code.Span[body[plan.CallSetup].Offset..body[plan.CallEnd].Offset]);

                // The old success label is exclusive to this condition.
                // Reverse it and send a mismatch to the ordinary badmatch exit.
                var test = body[plan.Test].Operands;
                Write(ExactEqualTest, (LabelTag, (int)test[0].Value), (XRegisterTag, 0));
                WriteTupleJoinOperand(output, test[2]);
                Write(Move, (YRegisterTag, 0), (XRegisterTag, 0));
                Write(Deallocate, (BeamWire.UnsignedTag, 1));
                output.WriteByte(Return);
                Copy(plan.Cold);
                Copy(plan.Cold + 1);
                Write(Deallocate, (BeamWire.UnsignedTag, 2));
                output.WriteByte(Return);
                Copy(plan.Cold - 4);
                Write(BadMatch, (XRegisterTag, 0));
                copied = body[plan.End].Offset;
                break;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void Copy(int index) => output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);

        void CopyMapped(int index, ClosedCatchListJoin plan)
        {
            int from = body[index].Offset;
            int end = body[index + 1].Offset;
            for (int operand = FirstStackOperandAtOrAfter(stackOperands, from);
                operand < stackOperands.Count && stackOperands[operand].Start < end;
                operand++)
            {
                var (offset, next, slot) = stackOperands[operand];
                output.Write(code.Span[from..offset]);
                BeamCompactWriter.Write(output, YRegisterTag, slot == plan.Input.Value ? 0 : 1);
                from = next;
            }

            output.Write(code.Span[from..end]);
        }

        void Write(byte opcode, params (int Tag, int Value)[] operands)
        {
            output.WriteByte(opcode);
            foreach (var (tag, value) in operands)
            {
                BeamCompactWriter.Write(output, tag, value);
            }
        }
    }

    private static ClosedCatchListJoin? PlanClosedCatchListJoin(
        IReadOnlyList<BeamInstruction> body,
        int entry,
        int end,
        int closed,
        BeamProjectionFlow flow
    )
    {
        int allocation = FindEntryFrameAllocation(body, entry, end);
        if (allocation < 0 || body[allocation] is not { Definition.Opcode: Allocate, Operands: [var size, _] }
            || size.Value < 3 || size.Value > BeamOperandParameters.MaximumRegister || body[closed].Operands is not [var payload] || !BareStack(payload, (int)size.Value))
        {
            return null;
        }

        int headTest = closed + 1;
        bool spillBeforeProjection = IsMove(body[headTest], X(0), payload);
        headTest += spillBeforeProjection ? 1 : 0;
        int projection = headTest + 1;
        BeamOperand tupleSource = spillBeforeProjection ? payload : X(0);
        if (body[headTest] is not { Definition.Opcode: IsTaggedTuple, Operands: [var failure, var tested, _, _] } || tested != tupleSource
            || body[projection] is not { Definition.Opcode: GetTupleElement, Operands: [var owner, _, var list] } || owner != tested
            || !BareStack(list, (int)size.Value))
        {
            return null;
        }

        int check = projection + 1;
        var headRegisters = new Dictionary<int, int>();
        var scratch = new HashSet<BeamOperand> { list };
        var mismatches = new List<int> { headTest };
        BeamOperand cursor = list;
        while (check + 1 < end && body[check] is
            { Definition.Opcode: IsNonemptyList, Operands: [var notCons, var verified] }
            && notCons == failure && verified == cursor)
        {
            if (headRegisters.Count + 1 >= FirstReservedXRegister
                || body[check + 1] is not { Definition.Opcode: GetList, Operands: [var unpacked, var head, var tail] }
                || unpacked != cursor || !BareStack(head, (int)size.Value) || !BareStack(tail, (int)size.Value)
                || head == tail || headRegisters.ContainsKey((int)tail.Value)
                || !headRegisters.TryAdd((int)head.Value, headRegisters.Count + 1))
            {
                return null;
            }

            scratch.Add(head);
            scratch.Add(tail);
            mismatches.Add(check);
            cursor = tail;
            check += 2;
        }

        int constructor = check + 2;
        int join = constructor + 4;
        mismatches.Add(check);
        if (headRegisters.Count == 0 || join + 3 >= end
            || body[check] is not { Definition.Opcode: IsNil, Operands: [var improper, var checkedTail] }
            || improper != failure || checkedTail != cursor
            || body[check + 1] is not { Definition.Opcode: TestHeap, Operands: [_, { Value.IsZero: true }] }
            || body[constructor] is not { Definition.Opcode: PutTuple, Operands: [var result, _, ..] } tuple || result != X(0)
            || tuple.Operands.Skip(2).Any(field => !IsFrameCopyLiteral(field)
                && (!BareStack(field, (int)size.Value) || !headRegisters.ContainsKey((int)field.Value)))
            || headRegisters.Keys.Any(slot => !tuple.Operands.Skip(2).Any(field =>
                field.Kind == BeamOperandParameters.Y && field.Value == slot))
            || body[constructor + 1] is not { Definition.Opcode: Jump, Operands: [var target] }
            || body[join - 1] is not { Definition.Opcode: Move, Operands: [var alternate, var defaultResult] }
            || defaultResult != result || !IsFrameCopyLiteral(alternate)
            || !flow.TryGetForwardLabel(check, (int)failure.Value, out int fallback)
            || fallback != constructor + 2 || !flow.HasOnlyPredecessors(fallback, mismatches)
            || !flow.TryGetExclusiveForwardTarget(
                constructor + 1,
                join - 1,
                (int)target.Value,
                out int continuation
            )
            || continuation != join || !IsMove(body[join + 1], result, payload)
            || body[join + 2] is not { Definition.Opcode: Move, Operands: [var input, var callArgument] }
            || callArgument != X(0) || input == payload || !BareStack(input, (int)size.Value) || scratch.Contains(input))
        {
            return null;
        }

        int call = join + 3;
        while (call < end && body[call].Definition.Opcode == Line)
        {
            call++;
        }

        int callEnd = call + 1;
        if (callEnd >= end)
        {
            return null;
        }

        bool savedStatus = IsMove(body[callEnd], X(0), input);
        int test = savedStatus ? callEnd + 1 : callEnd;
        BeamOperand statusSource = savedStatus ? input : X(0);
        if (test + 9 >= end
            || body[call] is not { Definition.Opcode: LocalCall or ExternalCall, Operands: [{ Value.IsOne: true }, _] }
            || body[test] is not { Definition.Opcode: ExactNotEqualTest, Operands: [var passed, var status, var expected] }
            || status != statusSource || !IsFrameCopyLiteral(expected))
        {
            return null;
        }

        int bad = test + 1;
        if (IsMove(body[bad], statusSource, X(0)))
        {
            bad++;
        }

        int successLabel = bad + 1;
        int cold = successLabel + 4;
        int finish = cold + 4;
        if (finish > end
            || body[bad] is not { Definition.Opcode: BadMatch, Operands: [var rejected] } || rejected != X(0)
            || !flow.TryGetSingleForwardTarget(test, (int)passed.Value, out int success) || success != successLabel
            || !IsMove(body[successLabel + 1], payload, X(0)) || !Release(successLabel + 2)
            || body[cold] is not { Definition.Opcode: Label }
            || body[cold + 1] is not { Definition.Opcode: Move, Operands: [var coldValue, var coldResult] }
            || coldResult != X(0) || !IsFrameCopyLiteral(coldValue) || !Release(cold + 2)
            || Enumerable.Range(finish, end - finish).Any(i => body[i].Definition.Opcode is not (Label or Line)))
        {
            return null;
        }

        int first = allocation + 1;
        while (first < closed && body[first].Definition.Opcode == InitYRegisters)
        {
            first++;
        }

        var handlers = Enumerable.Range(first, closed - first).Where(i => body[i].Definition.Opcode == CatchEnter).ToArray();
        if (handlers is not [int enter] || body[enter].Operands[0] != payload
            || body[closed - 2].Definition.Opcode is not (LocalCall or ExternalCall)
            || !flow.TryGetExclusiveForwardTarget(
                enter,
                closed - 2,
                (int)body[enter].Operands[1].Value,
                out int landing
            )
            || landing != closed - 1)
        {
            return null;
        }

        for (int index = first; index < projection; index++)
        {
            BeamInstruction instruction = body[index];
            if (LinearFrameSizeOperand(instruction.Definition.Opcode) >= 0
                || instruction.Definition.Opcode is Return or TailLocalCall or TailExternalCall or TrimFrame or InitYRegisters
                or TryEnter or TryCase or TryEnd or DebugLine or ExecutableLine
                or LoopReceive or LoopReceiveEnd or Wait or WaitTimeout or RemoveMessage or ReceiveTimeout
                || instruction.Definition.Opcode == CatchEnd && index != closed
                || instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.Y && operand != input && operand != payload)
                || flow.SuccessorsOf(index).Any(next => next != cold && (next < first
                    || next >= projection && !(index == headTest && (next == projection || next == fallback)))))
            {
                return null;
            }
        }

        return new(
            allocation,
            first,
            projection,
            spillBeforeProjection,
            constructor,
            join,
            join + 3,
            callEnd,
            test,
            cold,
            finish,
            input,
            headRegisters
        );

        bool Release(int index) => body[index] is { Definition.Opcode: Deallocate, Operands: [var width] }
            && width == size && body[index + 1].Definition.Opcode == Return;
    }

    private static BeamOperand X(int register) => new(BeamOperandParameters.X, register);
}
