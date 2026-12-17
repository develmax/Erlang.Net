using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? AnnotateCheckedIntegerOrderInputs(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(IsInteger)
            || !code.Span.Contains(IsGreaterOrEqual) && !code.Span.Contains(IsLess) && !code.Span.Contains(GcBifTwo)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream(code.Length);
        var bounds = new Dictionary<BeamOperand, (long? Lower, long? Upper)>();
        HashSet<int>? consumers = null;
        int copied = 0;
        for (int index = 0; index < body.Count; index++)
        {
            var instruction = body[index];
            if (instruction is { Definition.Opcode: Line })
            {
                continue;
            }

            if (instruction is
                {
                    Definition.Opcode: IsInteger,
                    Operands: [{ Kind: BeamOperandParameters.Label, Value.Sign: > 0 }, var tested]
                } && IsRegister(tested))
            {
                bounds.TryAdd(tested with { TypeIndex = null }, (null, null));
                continue;
            }

            if (bounds.Count == 0)
            {
                continue;
            }

            if (instruction is
                {
                    Definition.Opcode: IsGreaterOrEqual or IsLess,
                    Operands: [{ Kind: BeamOperandParameters.Label, Value.Sign: > 0 } failure, var left, var right]
                })
            {
                // beam_jump:is_lt_to_is_ge requires proof that both operands
                // are integers. Keep the comparison's own failure edge.
                if (instruction.Definition.Opcode == IsLess)
                {
                    bool first = left.Kind == BeamOperandParameters.Integer;
                    var register = first ? right : left;
                    var literal = first ? left : right;
                    if (literal.Kind == BeamOperandParameters.Integer && index + 1 < body.Count
                        && bounds.TryGetValue(register with { TypeIndex = null }, out var incoming))
                    {
                        var inclusive = literal with { Value = first ? literal.Value + 1 : literal.Value - 1 };
                        output.Write(code.Span[copied..instruction.Offset]);
                        output.WriteByte(IsGreaterOrEqual);
                        highestOpcode = Math.Max(highestOpcode, IsGreaterOrEqual);
                        BeamCompactWriter.Write(output, LabelTag, failure.Value);
                        if (!first)
                        {
                            BeamCompactWriter.Write(output, BeamWire.IntegerTag, inclusive.Value);
                        }

                        output.WriteByte(ExtendedTypedRegisterOperand);
                        WriteRegister(output, register);
                        int type = register.TypeIndex ?? GetOperandTypeIndex((IntegerTypeBits, incoming.Lower, incoming.Upper, null));
                        BeamCompactWriter.Write(output, BeamWire.UnsignedTag, type);
                        if (first)
                        {
                            BeamCompactWriter.Write(output, BeamWire.IntegerTag, inclusive.Value);
                        }

                        copied = body[index + 1].Offset;
                        Refine(register, inclusive, lower: first);
                        continue;
                    }
                }

                // beam_ssa_type:infer_relop and beam_bounds:infer_relop_types.
                // Annotate from the incoming interval and meet only on success.
                Annotate(instruction, 1);
                Annotate(instruction, 2);
                if (instruction.Definition.Opcode == IsGreaterOrEqual)
                {
                    Refine(left, right, lower: true);
                    Refine(right, left, lower: false);
                }

                continue;
            }

            if (instruction is { Definition.Opcode: GcBifTwo, Operands: [_, _, var operation, _, _, _] })
            {
                consumers ??= IntegerConsumers();
                if (consumers.Contains((int)operation.Value))
                {
                    Annotate(instruction, 3);
                    Annotate(instruction, 4);
                }
            }

            // A label can join an untested edge. Do not carry facts across
            // writes, calls, exceptional edges or unmodelled instructions.
            bounds.Clear();
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        HashSet<int> IntegerConsumers()
        {
            var names = atoms.Where(pair => GeneralEmitter.IsRegisterArithmeticOperator(pair.Key)).Select(pair => pair.Value).ToHashSet();

            return atoms.TryGetValue(ErlangModuleNames.Module, out int erlang)
                ? imports.Where(pair => pair.Key.Module == erlang && pair.Key.Arity == 2 && names.Contains(pair.Key.Function))
                    .Select(pair => pair.Value).ToHashSet()
                : [];
        }

        static bool IsRegister(BeamOperand operand) =>
            operand.Kind is BeamOperandParameters.X or BeamOperandParameters.Y;

        void Annotate(BeamInstruction instruction, int position)
        {
            var operand = instruction.Operands[position];
            if (operand.TypeIndex is null && IsRegister(operand) && bounds.TryGetValue(operand, out var range))
            {
                copied = AnnotateRegisterInput(
                    code,
                    output,
                    copied,
                    instruction,
                    position,
                    IntegerTypeBits,
                    range.Lower,
                    range.Upper
                );
            }
        }

        void Refine(BeamOperand operand, BeamOperand literal, bool lower)
        {
            if (literal.Kind != BeamOperandParameters.Integer || literal.Value < long.MinValue
                || literal.Value > long.MaxValue || !IsRegister(operand))
            {
                return;
            }

            BeamOperand register = operand with { TypeIndex = null };
            if (!bounds.TryGetValue(register, out var range))
            {
                return;
            }

            long bound = (long)literal.Value;
            if (lower)
            {
                range.Lower = range.Lower is long previous ? Math.Max(previous, bound) : bound;
            }
            else
            {
                range.Upper = range.Upper is long previous ? Math.Min(previous, bound) : bound;
            }

            if (range.Lower > range.Upper)
            {
                bounds.Remove(register);
            }
            else
            {
                bounds[register] = range;
            }
        }
    }
}
