using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? PreferCopiedTupleSourcesInX(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || (!code.Span.Contains(GetTupleElement) && !code.Span.Contains(PutList)))
        {
            return null;
        }

        var stackOperands = new List<(int Start, int End)>();
        IReadOnlyList<BeamInstruction> body;
        try
        {
            var header = new BeamCodeHeader(
                BeamWire.FormatVersion,
                highestOpcode,
                labelCount,
                exports.Count + locals.Count,
                code
            );
            body = BeamInstructionReader.Read(
                header,
                atoms.Count + 1,
                literalBytes.Count,
                recordStackOperand: (start, end, _) => stackOperands.Add((start, end))
            );
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        int position = 0;
        var copies = new Dictionary<BeamOperand, BeamOperand>();
        var overwritten = new HashSet<BeamOperand>();
        for (int index = 0; index + 1 < body.Count; index++)
        {
            // beam_ssa_codegen:prefer_xregs_is reads operands before pruning
            // the destination. Keep copies only across straight-line spills
            // and tuple projections. A new spill can reuse a clobbered X.
            if (body[index] is
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var input, { Kind: BeamOperandParameters.Unsigned },
                    { Kind: BeamOperandParameters.X, TypeIndex: null } result]
                })
            {
                if (copies.TryGetValue(input, out var alias) && !overwritten.Contains(alias))
                {
                    RewriteCopiedInputs(
                        body[index],
                        1,
                        input,
                        alias
                    );
                }

                if (copies.Count != 0)
                {
                    overwritten.Add(result);
                }

                continue;
            }

            if (body[index] is not
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } live,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } saved
                    ]
                })
            {
                copies.Clear();
                overwritten.Clear();
                continue;
            }

            if (overwritten.Count != 0)
            {
                foreach (var expired in copies.Where(pair => overwritten.Contains(pair.Value)).Select(pair => pair.Key).ToArray())
                {
                    copies.Remove(expired);
                }

                overwritten.Clear();
            }

            copies[saved] = live;
            BeamInstruction instruction = body[index + 1];
            if (live.Value.IsZero && index > 0 && index + 3 < body.Count
                && body[index - 1].Definition.Opcode is (LocalCall or ExternalCall)
                && instruction is
                {
                    Definition.Opcode: IsTaggedTuple,
                    Operands: [
                    { Kind: BeamOperandParameters.Label } failure,
                        var tested,
                    { Kind: BeamOperandParameters.Unsigned } arity,
                    { Kind: BeamOperandParameters.Atom }
                    ]
                }
                && failure.Value.Sign > 0 && tested == saved
                && body[index + 2] is
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [
                        var projected,
                    { Kind: BeamOperandParameters.Unsigned } field,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } destination
                    ]
                }
                && projected == saved && field.Value < arity.Value
                && body[index + 3] is
                {
                    Definition.Opcode: ExactEqualTest or ExactNotEqualTest,
                    Operands: [
                    { Kind: BeamOperandParameters.Label } comparisonFailure,
                        var compared,
                    {
                        Kind: BeamOperandParameters.Atom or BeamOperandParameters.Integer
                                or BeamOperandParameters.LiteralValue
                    }
                    ]
                }
                && comparisonFailure.Value.Sign > 0 && compared == destination)
            {
                // The tag test preserves the call result on both edges.
                // The projection writes the same field before the next test reads it.
                RewriteCopiedInputs(
                    instruction,
                    2,
                    saved,
                    live
                );
                RewriteCopiedInputs(
                    body[index + 2],
                    1,
                    saved,
                    live
                );

                continue;
            }

            int inputs = instruction switch
            {
                {
                    Definition.Opcode: PutList,
                    Operands: [_, _, { Kind: BeamOperandParameters.X, TypeIndex: null }]
                } when HasInitializedListCopySource(body, index, live) => 2,
                _ => 0
            };
            if (inputs == 0)
            {
                continue;
            }

            RewriteCopiedInputs(
                instruction,
                inputs,
                saved,
                live
            );
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void RewriteCopiedInputs(
            BeamInstruction instruction,
            int inputs,
            BeamOperand saved,
            BeamOperand live
        )
        {
            while (position < stackOperands.Count && stackOperands[position].Start < instruction.Offset)
            {
                position++;
            }

            // The decoder supplies exact offsets even when another operand is typed or literal.
            foreach (BeamOperand source in instruction.Operands.Take(inputs))
            {
                if (source.Kind != BeamOperandParameters.Y)
                {
                    continue;
                }

                var (start, end) = stackOperands[position++];
                if (source == saved)
                {
                    output.Write(code.Span[copied..start]);
                    BeamCompactWriter.Write(output, XRegisterTag, live.Value);
                    copied = end;
                }
            }
        }
    }

    // beam_ssa_codegen:prefer_xregs preserves the source of a spill
    // until either register changes. A contiguous group of X-to-Y copies
    // cannot overwrite an X input. Stop at the first other instruction.
    private byte[]? ScheduleCopiedTupleInputs(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || !(code.Span.Contains(GetTupleElement) || code.Span.Contains(IsNil) || code.Span.Contains(IsNonemptyList))
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 1; index + 1 < body.Count; index++)
        {
            // The input tuple stays rooted in the original live prefix.
            // Save the old X0 before extracting directly into the unary
            // argument. The call kills the temporary on every return.
            if (index + 4 < body.Count
                && body[index] is
                {
                    Definition.Opcode: GetTupleElement, Operands:
                    [{ Kind: BeamOperandParameters.X, Value.IsOne: true, TypeIndex: null } tupleInput,
                    { Kind: BeamOperandParameters.Unsigned } position, var temporary]
                }
                && temporary == tupleInput
                && body[index + 1] is
                {
                    Definition.Opcode: Allocate,
                    Operands: [{ Value.IsOne: true }, var liveCount]
                }
                && liveCount.Value == 2
                && body[index + 2] is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null } argument,
                    { Kind: BeamOperandParameters.Y, Value.IsZero: true, TypeIndex: null }]
                }
                && body[index + 3] is { Definition.Opcode: Move, Operands: [var projectedField, var argumentRegister] }
                && projectedField == tupleInput && argumentRegister == argument
                && body[index + 4] is { Definition.Opcode: LocalCall or ExternalCall, Operands: [{ Value.IsOne: true }, _] })
            {
                output.Write(code.Span[copied..body[index].Offset]);
                output.Write(code.Span[body[index + 1].Offset..body[index + 3].Offset]);
                output.WriteByte(GetTupleElement);
                WriteRegister(output, tupleInput);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, position.Value);
                WriteRegister(output, argument);
                copied = body[index + 4].Offset;
                index += 3;
                continue;
            }

            // prefer_xregs runs on the final copy intervals. Earlier frame
            // planning still needs to see the use of the stack home.
            if (body[index] is
                {
                    Definition.Opcode: IsNil or IsNonemptyList,
                    Operands: [{ Kind: BeamOperandParameters.Label } failure, var list]
                }
                && body[index - 1] is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } live,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } spill]
                }
                && SameProjectionRegister(list, spill))
            {
                output.Write(code.Span[copied..body[index].Offset]);
                output.WriteByte((byte)body[index].Definition.Opcode);
                BeamCompactWriter.Write(output, LabelTag, failure.Value);
                WriteMapJoinOperand(output, live with { TypeIndex = list.TypeIndex });
                copied = body[index + 1].Offset;
                continue;
            }

            if (body[index] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [{ Kind: BeamOperandParameters.Y, TypeIndex: null } saved, var field,
                    { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: true } result]
                })
            {
                continue;
            }

            int call = index + 1;
            while (call < body.Count && body[call].Definition.Opcode == Line)
            {
                call++;
            }

            if (call == body.Count || body[call] is not
                { Definition.Opcode: LocalCall or ExternalCall, Operands: [var arity, _] })
            {
                continue;
            }

            // Project the first argument before setup_args reloads the
            // tuple itself. Both operations only read the saved tuple.
            if (arity.Value == 2 && body[index - 1] is
                {
                    Definition.Opcode: Move,
                    Operands: [var source, { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsOne: true }]
                } && source == saved)
            {
                output.Write(code.Span[copied..body[index - 1].Offset]);
                output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
                output.Write(code.Span[body[index - 1].Offset..body[index].Offset]);
                copied = body[index + 1].Offset;

                continue;
            }

            for (int prior = index - 1; prior >= 0; prior--)
            {
                if (body[prior] is not
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } input,
                        { Kind: BeamOperandParameters.Y, TypeIndex: null } destination]
                    })
                {
                    break;
                }

                if (destination != saved)
                {
                    continue;
                }

                output.Write(code.Span[copied..body[index].Offset]);
                output.WriteByte(GetTupleElement);
                WriteRegister(output, input);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, field.Value);
                WriteRegister(output, result);
                copied = body[index + 1].Offset;
                break;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static bool HasInitializedListCopySource(
        IReadOnlyList<BeamInstruction> body,
        int copy,
        BeamOperand source
    )
    {
        int allocation = copy - 1;
        while (allocation >= 0 && body[allocation].Definition.Opcode == InitYRegisters)
        {
            allocation--;
        }

        return allocation >= 0 && body[allocation] is
        {
            Definition.Opcode: AllocateHeap,
            Operands: [_, _, var live]
        } && source.Value < live.Value;
    }
}
