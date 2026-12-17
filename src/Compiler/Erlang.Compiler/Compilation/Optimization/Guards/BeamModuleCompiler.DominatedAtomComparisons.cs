using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? AnnotateDominatedAtomComparisons(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || !code.Span.Contains(IsAtom)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 1; index < body.Count; index++)
        {
            if (body[index - 1] is
                {
                    Definition.Opcode: IsAtom,
                    Operands: [
                    { Kind: BeamOperandParameters.Label } alternative,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } checkedValue
                    ]
                }
                && alternative.Value > 0 && body[index].Definition.Opcode == Allocate
                && ReadDominatedAtomSelection(body, index, checkedValue) is { } selection)
            {
                copied = AnnotateRegisterInput(
                    code,
                    output,
                    copied,
                    selection,
                    0,
                    AtomTypeBits
                );

                continue;
            }

            if (body[index - 1] is not
                {
                    Definition.Opcode: IsAtom,
                    Operands:
                    [
                    { Kind: BeamOperandParameters.Label } rejected,
                    { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } tested
                    ]
                }
                || rejected.Value <= 0 || body[index] is not
                {
                    Definition.Opcode: ExactNotEqualTest,
                    Operands: [var failure, var input, { Kind: BeamOperandParameters.Atom }]
                } comparison || failure != rejected || input != tested)
            {
                continue;
            }

            // The comparison has no intervening label or definition. Its only
            // incoming edge is successful fall-through from the atom test.
            copied = AnnotateRegisterInput(
                code,
                output,
                copied,
                comparison,
                1,
                AtomTypeBits
            );
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    // A non-tail call clobbers X but preserves the caller's frame. Only
    // follow the success edge until the first label or unknown definition.
    private static BeamInstruction? ReadDominatedAtomSelection(
        IReadOnlyList<BeamInstruction> body, int start, BeamOperand tested
    )
    {
        var known = new HashSet<BeamOperand> { tested };
        bool crossedCall = false;
        for (int index = start; index < body.Count && known.Count != 0; index++)
        {
            var operation = body[index];
            switch (operation)
            {
                case { Definition.Opcode: Line }:
                    break;
                case { Definition.Opcode: Allocate, Operands: [_, var live] }:
                    known.RemoveWhere(op => op.Kind != BeamOperandParameters.X || op.Value >= live.Value);
                    break;
                case { Definition.Opcode: InitYRegisters }:
                    known.RemoveWhere(op => op.Kind == BeamOperandParameters.Y);
                    break;
                case
                {
                    Definition.Opcode: Move,
                    Operands: [var from, { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } to]
                }:
                    if (known.Contains(from))
                    {
                        known.Add(to);
                    }
                    else
                    {
                        known.Remove(to);
                    }
                    break;
                case { Definition.Opcode: LocalCall or ExternalCall }:
                    known.RemoveWhere(op => op.Kind == BeamOperandParameters.X);
                    crossedCall = true;
                    break;
                case
                {
                    Definition.Opcode: SelectValue,
                    Operands: [{ Kind: BeamOperandParameters.Y, TypeIndex: null } input, _, _, _, _, _, _, ..]
                } when crossedCall && known.Contains(input) && IsAtomEntrySelection(operation.Operands):
                    return operation;
                default:
                    return null;
            }
        }

        return null;
    }
}
