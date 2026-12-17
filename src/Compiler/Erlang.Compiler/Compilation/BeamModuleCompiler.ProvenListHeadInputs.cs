using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? AnnotateProvenListOperands(
        ReadOnlyMemory<byte> code,
        int labelCount,
        IReadOnlyDictionary<int, int> localResultEntries
    )
    {
        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 })
        {
            return null;
        }

        int headImport = atoms.TryGetValue(AutoImportNames.Hd, out int headAtom)
            && atoms.TryGetValue(ErlangModuleNames.Module, out int erlangAtom)
            ? imports.GetValueOrDefault((erlangAtom, headAtom, 1), -1) : -1;
        if (headImport < 0 && !code.Span.Contains(IsNil))
        {
            return null;
        }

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
            body = BeamInstructionReader.Read(header, atoms.Count + 1, literalBytes.Count);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }

        string[] atomNames = atoms.OrderBy(pair => pair.Value).Select(pair => pair.Key).ToArray();
        var producers = imports.Where(pair =>
                atomNames[pair.Key.Module - 1] == ListModuleNames.Module
                && (atomNames[pair.Key.Function - 1], pair.Key.Arity) is
                    (ListModuleNames.Reverse or ListModuleNames.Flatten, 1)
                    or (ListModuleNames.Map or ListModuleNames.Filter, 2))
            .Select(pair => pair.Value).ToHashSet();
        using var output = new MemoryStream();
        BeamProjectionFlow? flow = null;
        Dictionary<int, (string Name, int Arity)>? functionsByEntry = null;
        (string Name, int Arity) signature = default;
        int entry = -1;
        int copied = 0;
        for (int index = 0; index + 1 < body.Count; index++)
        {
            BeamInstruction instruction = body[index];
            if (instruction is { Definition.Opcode: FunctionInfo, Operands: [_, var function, var arity] })
            {
                signature = (atomNames[(int)function.Value - 1], (int)arity.Value);
                entry = body[index + 1].Definition.Opcode == Label && !exportedFunctions.Contains(signature) ? index + 1 : -1;
                continue;
            }

            if (instruction is
                {
                    Definition.Opcode: IsNil,
                    Operands: [_, { Kind: BeamOperandParameters.X, TypeIndex: null } list]
                } && HasProvenNilInput(index, (int)list.Value))
            {
                const int nilInput = 1;
                copied = AnnotateRegisterInput(
                    code,
                    output,
                    copied,
                    instruction,
                    nilInput,
                    ProperListTypeBits
                );
                continue;
            }

            if (headImport < 0 || entry < 0 || instruction is not
                {
                    Definition.Opcode: BifOne,
                    Operands: [
                    { Kind: BeamOperandParameters.Failure }, var import,
                    { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } source,
                    { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } destination]
                }
                || import.Value != headImport)
            {
                continue;
            }

            flow ??= new BeamProjectionFlow(body);
            if (flow.ReadProperListEntryOrigins(
                index,
                entry,
                source,
                argument => HasNonemptyListEntryFact(signature, argument)
            ))
            {
                output.Write(code.Span[copied..instruction.Offset]);
                output.WriteByte(GetHead);
                WriteRegister(source);
                WriteRegister(destination);
                copied = body[index + 1].Offset;
                continue;
            }

            if (!flow.ReadProperListEntryOrigins(
                index,
                entry,
                source,
                argument => HasProperListEntryFact(signature, argument)
            ))
            {
                continue;
            }

            // The entry proof includes nil. Keep the fallible BIF and record its input type.
            const int headInput = 2;
            copied = AnnotateRegisterInput(
                code,
                output,
                copied,
                instruction,
                headInput,
                ProperListTypeBits
            );
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        bool HasProvenNilInput(int index, int tested)
        {
            int prior = index - 1;
            while (prior >= 0 && body[prior].Definition.Opcode == Line)
            {
                prior--;
            }

            if (entry >= 0 && prior == entry)
            {
                return tested < signature.Arity
                    && (HasProperListEntryFact(signature, tested) || HasListEntryFactWithCallResults(signature, tested));
            }

            if (tested == 0 && HasProvenListResult(prior))
            {
                return true;
            }

            // Tuple guards inspect the head without defining either
            // register. Only propagate the tail fact on their success path.
            int guardEnd = prior;
            while (prior > 0 && body[prior].Definition.Opcode is IsTuple or IsTaggedTuple or TestArity)
            {
                prior--;
            }

            if (prior != guardEnd)
            {
                if (body[prior] is not { Definition.Opcode: GetList, Operands: [_, var head, _] })
                {
                    return false;
                }

                for (int guard = prior + 1; guard <= guardEnd; guard++)
                {
                    if (!SameProjectionRegister(body[guard].Operands[1], head))
                    {
                        return false;
                    }
                }
            }

            // A checked tail of a proper list is also proper. The head
            // projection carries no such guarantee.
            if (prior <= 0 || body[prior] is not
                {
                    Definition.Opcode: GetList or GetTail,
                    Operands: [{ Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } original,
                        .., { Kind: BeamOperandParameters.X, TypeIndex: null } tail]
                } || tail.Value != tested)
            {
                return false;
            }

            if (entry >= 0 && (flow ??= new BeamProjectionFlow(body)).ReadProperListEntryOrigins(
                prior,
                entry,
                original,
                argument => HasProperListEntryFact(signature, argument)
            ))
            {
                return true;
            }

            return original.Kind == BeamOperandParameters.X && original.Value.IsZero
                && body[prior - 1] is
                {
                    Definition.Opcode: IsNonemptyList, Operands: [_, var checkedSource]
                } && SameProjectionRegister(original, checkedSource) && HasProvenListResult(prior - 2);
        }

        bool HasProvenListResult(int call)
        {
            // beam_call_types guarantees a proper result on success,
            // including when the external function has an error path.
            // reverse/2 intentionally has no such unconditional guarantee.
            if (call >= 0 && body[call] is { Definition.Opcode: ExternalCall, Operands: [_, var import] })
            {
                return producers.Contains((int)import.Value);
            }

            if (call < 0 || body[call] is not { Definition.Opcode: LocalCall, Operands: [_, var callee] })
            {
                return false;
            }

            if (localResultEntries.GetValueOrDefault((int)callee.Value) == ProperListTypeBits)
            {
                return true;
            }

            functionsByEntry ??= IndexFunctionEntries();

            return functionsByEntry.TryGetValue((int)callee.Value, out var called)
                && (ReadPrivateEntryFacts()?.ProvesProperListResult(called) == true
                    || ReadPrivateEntryFacts(includeListResults: true)?.ProvesProperListResult(called) == true
                    || properListSourceFunctions.TryGetValue(called, out var function)
                    && function.HasNilTerminatedMapperResult);
        }

        Dictionary<int, (string Name, int Arity)> IndexFunctionEntries()
        {
            var entries = new Dictionary<int, (string Name, int Arity)>();
            for (int index = 0; index + 1 < body.Count; index++)
            {
                if (body[index] is { Definition.Opcode: FunctionInfo, Operands: [_, var function, var arity] }
                    && body[index + 1] is { Definition.Opcode: Label, Operands: [var label] })
                {
                    entries.Add((int)label.Value, (atomNames[(int)function.Value - 1], (int)arity.Value));
                }
            }

            return entries;
        }

        void WriteRegister(BeamOperand register)
        {
            int tag = register.Kind == BeamOperandParameters.X ? XRegisterTag : YRegisterTag;
            BeamCompactWriter.Write(output, tag, (int)register.Value);
        }
    }

    private byte[]? AnnotateHeadsAfterNilFailure(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || !code.Span.Contains(IsNil)
            || !atoms.TryGetValue(AutoImportNames.Hd, out int hd)
            || !atoms.TryGetValue(ErlangModuleNames.Module, out int erlang)
            || !imports.TryGetValue((erlang, hd, 1), out int imported)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        int head = emittedImports?[imported] ?? imported;
        BeamProjectionFlow? flow = null;
        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 0; index < body.Count; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: BifOne,
                    Operands: [
                    { Kind: BeamOperandParameters.Failure }, var operation,
                    { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } source, _]
                }
                || operation.Value != head || !(flow ??= new BeamProjectionFlow(body)).FollowsFailedNilTest(index, source))
            {
                continue;
            }

            // Only nil is excluded. Preserve the error edge of hd on a
            // non-list, even when the final argument load was eliminated.
            const int headInput = 2;
            copied = AnnotateRegisterInput(
                code,
                output,
                copied,
                body[index],
                headInput,
                NonNilTypeBits
            );
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private sealed partial class BeamProjectionFlow
    {
        internal bool FollowsFailedNilTest(int index, BeamOperand source)
        {
            while (index > 0 && body[index - 1].Definition.Opcode == Line)
            {
                index--;
            }

            return index > 0 && body[index - 1] is { Definition.Opcode: Label, Operands: [var label] }
                && predecessors[index - 1] is [int test] && test < index - 1
                && body[test] is { Definition.Opcode: IsNil, Operands: [var failure, var value] }
                && failure.Value == label.Value && test + 1 != index - 1
                && SameProjectionRegister(source, value);
        }
    }
}
