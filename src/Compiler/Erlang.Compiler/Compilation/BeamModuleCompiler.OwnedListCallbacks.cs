using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? TypeOwnedListCallback(ReadOnlyMemory<byte> code, int labelCount)
    {
        var owned = TypeRegisteredListCallback(code, labelCount);
        code = owned ?? code;
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(CallFun)
            || !code.Span.Contains(IsFunction) && !code.Span.Contains(IsFunctionWithArity)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return owned;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 0; index + 1 < body.Count; index++)
        {
            if (body[index] is not { Definition.Opcode: CallFun, Operands: [var arity] }
                || GeneralEmitter.GuardedCallTag(body, index, (int)arity.Value) is not { } tag)
            {
                continue;
            }

            output.Write(code.Span[copied..body[index].Offset]);
            output.WriteByte(CallFunTyped);
            BeamCompactWriter.Write(output, AtomTag, Intern(tag));
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, arity.Value);
            output.WriteByte(ExtendedTypedRegisterOperand);
            BeamCompactWriter.Write(output, XRegisterTag, arity.Value);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, GetOperandTypeIndex((FunTypeBits, null, null, null)));
            copied = body[index + 1].Offset;
        }

        if (copied == 0)
        {
            return owned;
        }

        highestOpcode = Math.Max(highestOpcode, CallFunTyped);
        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static bool TraceCallbackCopy(BeamInstruction instruction, ref BeamOperand callee)
    {
        if (instruction.Operands[1] == callee)
        {
            callee = instruction.Operands[0];
        }
        else if (instruction.Definition.Opcode == Swap && instruction.Operands[0] == callee)
        {
            callee = instruction.Operands[1];
        }

        return callee.Kind is BeamOperandParameters.X or BeamOperandParameters.Y;
    }

    private sealed partial class GeneralEmitter
    {
        // beam_ssa_codegen:fun_call_tag uses safe only for a matching arity.
        // Follow copies on the success edge, stopping at joins and clobbers.
        internal static string? GuardedCallTag(IReadOnlyList<BeamInstruction> body, int call, int arity)
        {
            var callee = new BeamOperand(BeamOperandParameters.X, arity);
            for (int index = call - 1; index >= 0; index--)
            {
                var instruction = body[index];
                switch (instruction.Definition.Opcode)
                {
                    case Line:
                        continue;
                    case Move:
                    case Swap:
                        if (!TraceCallbackCopy(instruction, ref callee))
                        {
                            return null;
                        }

                        continue;
                    case Allocate:
                        if (callee.Kind != BeamOperandParameters.X || callee.Value >= instruction.Operands[1].Value)
                        {
                            return null;
                        }

                        continue;
                    case IsFunction:
                    case IsFunctionWithArity:
                        if (instruction.Operands[1] != callee)
                        {
                            return null;
                        }

                        return instruction.Operands is [_, _, { Kind: BeamOperandParameters.Integer } expected] && expected.Value == arity
                            ? SafeFunctionCallAtom : UncheckedArityCallAtom;
                    default:
                        return null;
                }
            }

            return null;
        }
    }

    private byte[]? TypeRegisteredListCallback(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || closures.Count == 0
            || !code.Span.Contains(CallFun) || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int entry = 0; entry + 12 < body.Count; entry++)
        {
            int afterCall;
            int closure;
            if (ReadReturningCallback(body, entry) is { } mapped)
            {
                closure = mapped.Target;
                output.Write(code.Span[copied..body[mapped.Call].Offset]);
                afterCall = mapped.Call + 1;
            }
            else if (ReadOwnedListCallbackTarget(body, entry) is int effect)
            {
                closure = effect;
                int list = entry + 2;
                afterCall = entry + 8;
                output.Write(code.Span[copied..body[list].Offset]);
                output.WriteByte(Allocate);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 2);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 2);
                output.Write(code.Span[body[entry + 5].Offset..body[entry + 6].Offset]);
                output.WriteByte(GetList);
                BeamCompactWriter.Write(output, XRegisterTag, 0);
                BeamCompactWriter.Write(output, XRegisterTag, 0);
                BeamCompactWriter.Write(output, YRegisterTag, 0);

                // beam_ssa_codegen's known-target call_fun2 registers the same lambda
                // as make_fun3. beam_asm resolves both through the lambda table.
            }
            else
            {
                continue;
            }

            output.WriteByte(CallFunTyped);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, closure);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
            output.WriteByte(ExtendedTypedRegisterOperand);
            BeamCompactWriter.Write(output, XRegisterTag, 1);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, GetOperandTypeIndex((FunTypeBits, null, null, null)));
            copied = body[afterCall].Offset;
        }

        if (copied == 0)
        {
            return null;
        }

        highestOpcode = Math.Max(highestOpcode, CallFunTyped);
        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private byte[]? ScheduleSavedTupleCallbackArguments(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || closures.Count == 0
            || !code.Span.Contains(ExternalCall) || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        BeamOperand x0 = new(BeamOperandParameters.X, 0);
        BeamOperand x1 = new(BeamOperandParameters.X, 1);
        BeamOperand x2 = new(BeamOperandParameters.X, 2);
        var closureEntries = closures.Select(closure => MapClosureEntryLabel(closure.Entry)).ToHashSet();
        using var output = new MemoryStream();
        int copied = 0;
        for (int entry = 0; entry + 11 < body.Count; entry++)
        {
            if (body[entry] is not { Definition.Opcode: Label, Operands: [var label] }
                || !closureEntries.Contains((int)label.Value)
                || body[entry + 1] is not { Definition.Opcode: IsTuple, Operands: [var failure, var tuple] }
                || body[entry + 2] is not { Definition.Opcode: TestArity, Operands: [var sizeFailure, var sized, var size] }
                || failure != sizeFailure || tuple != x0 || sized != x0 || size.Value != 2
                || body[entry + 3] is not { Definition.Opcode: Allocate, Operands: [var width, var live] }
                || width.Value != 3 || live.Value != 3
                || body[entry + 4] is not
                { Definition.Opcode: Move, Operands: [var incoming, { Kind: BeamOperandParameters.Y, TypeIndex: null } saved] }
                || incoming != x1
                || body[entry + 5] is not
                {
                    Definition.Opcode: GetTupleElement, Operands: [var firstSource, var firstField,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } first]
                }
                || firstSource != x0 || !firstField.Value.IsZero || first == saved
                || body[entry + 6] is not
                {
                    Definition.Opcode: GetTupleElement, Operands: [var secondSource, var secondField,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } second]
                }
                || secondSource != x0 || !secondField.Value.IsOne || second == first || second == saved
                || !IsMove(body[entry + 7], first, x1) || !IsMove(body[entry + 8], saved, x0))
            {
                continue;
            }

            int call = FirstInstructionAfterLines(entry + 9);
            if (call + 4 >= body.Count || body[call] is not
                { Definition.Opcode: ExternalCall, Operands: [{ Value: var arity }, _] }
                || arity != 3 || !IsMove(body[call + 1], first, x1)
                || !IsMove(body[call + 2], second, x2) || !IsMove(body[call + 3], saved, x0))
            {
                continue;
            }

            int tail = FirstInstructionAfterLines(call + 4);
            if (tail >= body.Count || body[tail] is not
                { Definition.Opcode: TailExternalCallWithFrame, Operands: [{ Value: var tailArity }, _, var released] }
                || tailArity != arity || released != width)
            {
                continue;
            }

            // The checked projections only write stack registers. Use the live
            // incoming X before loading the same outgoing X with the first field.
            output.Write(code.Span[copied..body[entry + 7].Offset]);
            output.WriteByte(Move);
            WriteRegister(output, x1);
            WriteRegister(output, x0);
            output.Write(code.Span[body[entry + 7].Offset..body[entry + 8].Offset]);
            output.Write(code.Span[body[entry + 9].Offset..body[call + 1].Offset]);
            int[] order = [call + 1, call + 2, call + 3];
            SortOutgoingStackLoads(body, order);
            foreach (int move in order)
            {
                output.Write(code.Span[body[move].Offset..body[move + 1].Offset]);
            }

            copied = body[call + 4].Offset;
            entry = tail;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        int FirstInstructionAfterLines(int start)
        {
            while (start < body.Count && body[start].Definition.Opcode == Line)
            {
                start++;
            }

            return start;
        }
    }

    private int? ReadOwnedListCallbackTarget(IReadOnlyList<BeamInstruction> body, int entry)
    {
        BeamOperand x0 = new(BeamOperandParameters.X, 0);
        BeamOperand x1 = new(BeamOperandParameters.X, 1);
        BeamOperand y0 = new(BeamOperandParameters.Y, 0);
        BeamOperand y1 = new(BeamOperandParameters.Y, 1);
        if (entry == 0 || body[entry - 1] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, { Value: var arity }] }
            || arity != 2 || body[entry] is not { Definition.Opcode: Label, Operands: [var label] }
            || body[entry + 1] is not
            { Definition.Opcode: IsNonemptyList, Operands: [var empty, var checkedList] }
            || checkedList != x0 || body[entry + 2] is not
            { Definition.Opcode: GetList, Operands: [var source, var head, var tail] }
            || source != x0 || head != new BeamOperand(BeamOperandParameters.X, 2)
            || tail != new BeamOperand(BeamOperandParameters.X, 3)
            || body[entry + 3] is not { Definition.Opcode: Allocate, Operands: [{ Value: var width }, { Value: var live }] }
            || width != 2 || live != 4 || !IsMove(body[entry + 4], tail, y0) || !IsMove(body[entry + 5], x1, y1)
            || !IsMove(body[entry + 6], head, x0)
            || body[entry + 7] is not { Definition.Opcode: CallFun, Operands: [{ Value.IsOne: true }] }
            || !IsMove(body[entry + 8], y1, x1) || !IsMove(body[entry + 9], y0, x0)
            || body[entry + 10] is not
            { Definition.Opcode: TailLocalCallWithFrame, Operands: [{ Value: var recurArity }, var recur, var release] }
            || recurArity != 2 || recur.Value != label.Value || release.Value != width
            || body[entry + 11] is not { Definition.Opcode: Label, Operands: [var emptyLabel] }
            || emptyLabel.Value != empty.Value || body[entry + 12].Definition.Opcode != Return
            || exports.Any(item => MapEmittedLabel(item.Entry) == label.Value)
            || closures.Any(item => MapClosureEntryLabel(item.Entry) == label.Value))
        {
            return null;
        }

        return ReadUniqueCallbackSource(body, label, entry + 10);
    }

    private (int Call, int Target)? ReadReturningCallback(
        IReadOnlyList<BeamInstruction> body,
        int entry
    )
    {
        if (entry == 0 || body[entry - 1] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, { Value: var arity }] }
            || arity != 2 || body[entry] is not { Definition.Opcode: Label, Operands: [var label] }
            || exports.Any(item => MapEmittedLabel(item.Entry) == label.Value)
            || closures.Any(item => MapClosureEntryLabel(item.Entry) == label.Value))
        {
            return null;
        }

        BeamOperand x0 = new(BeamOperandParameters.X, 0);
        BeamOperand x1 = new(BeamOperandParameters.X, 1);
        BeamOperand x2 = new(BeamOperandParameters.X, 2);
        BeamOperand y0 = new(BeamOperandParameters.Y, 0);
        BeamOperand y1 = new(BeamOperandParameters.Y, 1);
        if (body[entry + 1] is not { Definition.Opcode: IsNonemptyList, Operands: [_, var list] }
            || list != x0
            || body[entry + 2] is not { Definition.Opcode: Allocate, Operands: [{ Value: var size }, { Value: var live }] }
            || size != 2 || live != 2 || !IsMove(body[entry + 3], x1, y1)
            || body[entry + 4] is not { Definition.Opcode: GetList, Operands: [var input, var head, var tail] }
            || input != x0 || head != x0 || tail != y0)
        {
            return null;
        }

        // Prove both incoming edges. The applicand is still the second
        // parameter here, and recursion restores that exact value from Y1.
        int call = entry + 5;
        if (body[call].Definition.Opcode == Line)
        {
            call++;
        }

        if (body[call] is not { Definition.Opcode: CallFun, Operands: [{ Value.IsOne: true }] }
            || !IsMove(body[call + 1], y0, x2) || !IsMove(body[call + 2], y1, x1)
            || !IsMove(body[call + 3], x0, y1)
            || body[call + 4] is not { Definition.Opcode: TrimFrame, Operands: [{ Value.IsOne: true }, { Value.IsOne: true }] }
            || !IsMove(body[call + 5], x2, x0))
        {
            return null;
        }

        int self = call + 6;
        if (body[self].Definition.Opcode == Line)
        {
            self++;
        }

        if (self >= body.Count || body[self] is not { Definition.Opcode: LocalCall, Operands: [var count, var next] }
            || count.Value != 2 || next.Value != label.Value)
        {
            return null;
        }

        return ReadUniqueCallbackSource(body, label, self) is int target ? (call, target) : null;
    }

    private int? ReadUniqueCallbackSource(IReadOnlyList<BeamInstruction> body, BeamOperand label, int self)
    {
        var callee = new BeamOperand(BeamOperandParameters.X, 1);
        int caller = -1;
        for (int index = 0; index < body.Count; index++)
        {
            if (index == self || !body[index].Operands.Any(operand => operand.Value == label.Value
                && operand.Kind is BeamOperandParameters.Label or BeamOperandParameters.Failure))
            {
                continue;
            }

            if (caller >= 0 || body[index].Definition.Opcode is not (LocalCall or TailLocalCall or TailLocalCallWithFrame)
                || body[index].Operands is not [{ Value: var count }, var target, ..]
                || count != 2 || target.Value != label.Value)
            {
                return null;
            }

            caller = index;
        }

        if (caller <= 0)
        {
            return null;
        }

        for (int index = caller - 1; index >= 0; index--)
        {
            BeamInstruction instruction = body[index];
            // A returning call kills the X bank. Only a live stack value
            // survives it. Undo each trim before following the previous copy.
            switch (instruction.Definition.Opcode)
            {
                case MakeFun:
                    if (instruction.Operands is [var lambda, var destination, var count, ..]
                        && destination == callee && lambda.Value < closures.Count
                        && closures[(int)lambda.Value] is { } owned
                        && count.Value == owned.CaptureCount && owned.Arity == owned.CaptureCount + 1)
                    {
                        return (int)lambda.Value;
                    }

                    return null;
                case Line:
                case IsLess:
                case IsTuple:
                case TestArity:
                    continue;
                case Move:
                case Swap:
                    if (!TraceCallbackCopy(instruction, ref callee))
                    {
                        return null;
                    }

                    continue;
                case TrimFrame:
                    if (callee.Kind == BeamOperandParameters.Y)
                    {
                        if (callee.Value >= instruction.Operands[1].Value)
                        {
                            return null;
                        }

                        callee = new BeamOperand(BeamOperandParameters.Y, callee.Value + instruction.Operands[0].Value);
                    }

                    continue;
                case LocalCall:
                case ExternalCall:
                    if (callee.Kind != BeamOperandParameters.Y)
                    {
                        return null;
                    }

                    continue;
                case GcBifOne:
                case GcBifTwo:
                case GcBifThree:
                    if (callee.Kind != BeamOperandParameters.Y || instruction.Operands[^1] == callee)
                    {
                        return null;
                    }

                    continue;
                case GetTupleElement:
                    if (instruction.Operands[^1] == callee)
                    {
                        return null;
                    }

                    continue;
            }

            break;
        }

        return null;
    }
}
