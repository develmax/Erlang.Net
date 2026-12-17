namespace Erlang.Tests;

/// <summary>
/// OTP can remove the normal continuation of a protected call. Prove it
/// from the code being admitted. Never infer failure from the handler label.
/// </summary>
internal static class BeamClosedFailureProofChecks
{
    private const string InvalidProof = "A protected call lost its non-return proof boundary.";

    internal static void CheckTailRaise(byte[] image)
    {
        var code = BeamLinkedCodeReader.ReadUnbound(image);
        var target = Function(code, "choose");
        var caller = Function(code, "caught");
        int call = Find(code, target, BeamOnLoadNames.ExternalLast);
        if (!BeamRaiseEmptyTraceProof.ProveTail(code, target, call)
            || !BeamNoReturnAnalysis.Local(code, target.EntryLabel)
            || BeamRaiseEmptyTraceProof.Prove(code, target, call))
        {
            throw new InvalidOperationException(InvalidProof);
        }

        // Only a known exception class and a literal empty trace guarantee
        // failure. A bad class or bad trace can make raise/3 return badarg.
        BeamOperand exception = code.Instructions[call - 1].Operands[0];
        foreach (var modified in new[]
            {
                ReplaceSource(code, call - 1, new(BeamOperandParameters.X, 1)),
                ReplaceSource(code, call - 2, exception)
            })
        {
            if (BeamRaiseEmptyTraceProof.ProveTail(modified, target, call)
                || BeamNoReturnAnalysis.Local(modified, target.EntryLabel))
            {
                throw new InvalidOperationException(InvalidProof);
            }

            RequireInvalidFrame(modified, caller);
        }
    }

    internal static void CheckClosedCalls(byte[] image)
    {
        var code = BeamLinkedCodeReader.ReadUnbound(image);
        var caller = Function(code, "observe_two_fields");
        int call = Find(code, caller, BeamRegisterNames.Call);

        bool Fails(BeamLinkedCode candidate, bool handler = true) =>
            BeamLiteralCallFailureProof.Prove(
                candidate,
                caller,
                call,
                handler
            );

        if (!Fails(code) || Fails(code, handler: false))
        {
            throw new InvalidOperationException(InvalidProof);
        }

        // The only caller passes a two-element tuple to a three-field match.
        // An exported entry, an unknown input, or a matching tuple must each
        // invalidate the closed-call proof independently.
        var entry = Function(code, "outer");
        int incoming = Range(entry).Single(index =>
            code.Instructions[index].Definition.Name == BeamRegisterNames.Call
                && code.Instructions[index].Operands[1].Value == caller.EntryLabel);
        var triple = new BeamOperand(
            BeamOperandParameters.LiteralValue,
            Array.FindIndex(code.Structure.Literals.ToArray(), value => value is TupleTerm { Items.Count: 3 })
        );
        if (triple.Value.Sign < 0)
        {
            throw new InvalidOperationException(InvalidProof);
        }

        foreach (var modified in new[]
            {
                code with { Exports = [.. code.Exports, caller] },
                ReplaceSource(code, incoming - 1, new(BeamOperandParameters.X, 0)),
                ReplaceSource(code, incoming - 1, triple)
            })
        {
            if (Fails(modified))
            {
                throw new InvalidOperationException(InvalidProof);
            }

            RequireInvalidFrame(modified, caller);
        }

        // A typed reference to X0 is the same register. Its annotation does
        // not provide a second, stale copy of the original argument.
        var callee = Function(code, "two_fields");
        int test = Find(code, callee, BeamGeneralOpcodeNames.TupleArity);
        var typed = ReplaceOperand(
            code,
            test,
            1,
            new(BeamOperandParameters.X, 0, TypeIndex: 0)
        );
        if (!Fails(typed) || Fails(ReplaceSource(typed, incoming - 1, triple)))
        {
            throw new InvalidOperationException(InvalidProof);
        }

        var project = Function(code, "project_unsafe");
        int element = Find(code, project, BeamGeneralOpcodeNames.BinaryBif);
        if (!BeamLiteralCallFailureProof.FailsWithLiterals(code, code.Instructions[element]))
        {
            throw new InvalidOperationException(InvalidProof);
        }

        foreach (var value in new[] { triple, new BeamOperand(BeamOperandParameters.X, 0) })
        {
            var returning = ReplaceOperand(
                code,
                element,
                3,
                value
            );
            if (BeamLiteralCallFailureProof.FailsWithLiterals(returning, returning.Instructions[element]))
            {
                throw new InvalidOperationException(InvalidProof);
            }

            RequireInvalidFrame(returning, project);
        }
    }

    private static BeamLinkedFunction Function(BeamLinkedCode code, string name) =>
        code.Functions.Single(function => function.Name == name);

    private static IEnumerable<int> Range(BeamLinkedFunction function) =>
        Enumerable.Range(function.FirstInstructionIndex, function.EndInstructionIndex - function.FirstInstructionIndex);

    private static int Find(BeamLinkedCode code, BeamLinkedFunction function, string opcode) =>
        Range(function).Single(index => code.Instructions[index].Definition.Name == opcode);

    private static BeamLinkedCode ReplaceSource(BeamLinkedCode code, int pc, BeamOperand source)
    {
        if (code.Instructions[pc].Definition.Name != BeamLinkNames.Move)
        {
            throw new InvalidOperationException(InvalidProof);
        }

        return ReplaceOperand(
            code,
            pc,
            0,
            source
        );
    }

    private static BeamLinkedCode ReplaceOperand(
        BeamLinkedCode code,
        int pc,
        int index,
        BeamOperand operand
    )
    {
        var body = code.Instructions.ToArray();
        var operands = body[pc].Operands.ToArray();
        operands[index] = operand;
        body[pc] = body[pc] with { Operands = operands };

        return code with { Instructions = body };
    }

    private static void RequireInvalidFrame(BeamLinkedCode code, BeamLinkedFunction caller)
    {
        try
        {
            BeamFrameValidation.Validate(
                code,
                caller,
                new Dictionary<int, BeamReceivePlan>(),
                false,
                _ => { }
            );
        }
        catch (InvalidDataException error) when (error.Message == BeamOnLoadDiagnostics.Frame)
        {
            return;
        }

        throw new InvalidOperationException(InvalidProof);
    }
}
