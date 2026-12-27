using P = Erlang.BeamOperandParameters;
using static Erlang.Tests.BeamTrimmedExceptionNames;

namespace Erlang.Tests;

internal static class BeamTrimmedExceptionChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Positive, AdmitsLiteralThrow);
        test(Mutation, RefusesRegisterTransfer);
        test(Continuation, RefusesOtherTails);
        test(Roots, ChecksBothFrames);
    }

    // The two paths from sys_core_fold:opt_lc_body_1/3 reach a shared
    // throw/1 before and after trim. Two slots are enough to model both
    // the removed Y0 and a surviving Y1 in a linked instruction fixture.
    private const int Join = 3;
    private const int ReasonMove = 6;
    private const int Location = 7;
    private const int Tail = 8;
    private static readonly BeamOperand argument = new(P.X, 0);
    private static readonly BeamOperand reason = new(P.Atom, 3);

    private static BeamOperand Number(int value) => new(P.Unsigned, value);

    private static BeamInstruction Instruction(int offset, string opcode, params BeamOperand[] operands)
        => new(offset, BeamOpcodeCatalog.All.Single(definition => definition.Name == opcode), operands);

    private static BeamLinkedCode Fixture(string target = ErlangModuleNames.Throw)
    {
        BeamInstruction[] instructions =
        [
            Instruction(
                0,
                BeamLinkNames.Allocate,
                Number(2),
                Number(1)
            ),
            Instruction(
                1,
                BeamLinkNames.Move,
                argument,
                new(P.Y, 0)
            ),
            Instruction(
                2,
                BeamLinkNames.Move,
                argument,
                new(P.Y, 1)
            ),
            Instruction(
                3,
                BeamLinkNames.IntegerTest,
                new(P.Label, Join),
                argument
            ),
            Instruction(
                4,
                BeamGeneralOpcodeNames.Trim,
                Number(1),
                Number(1)
            ),
            Instruction(5, BeamLinkNames.Label, Number(Join)),
            Instruction(
                ReasonMove,
                BeamLinkNames.Move,
                reason,
                argument
            ),
            Instruction(Location, BeamLinkNames.Line, Number(0)),
            Instruction(
                Tail,
                BeamOnLoadNames.ExternalLast,
                Number(1),
                Number(0),
                Number(2)
            )
        ];
        var function = new BeamLinkedFunction(
            Module,
            Function,
            1,
            1,
            2,
            0,
            instructions.Length
        );
        var header = new BeamCodeHeader(
            0,
            instructions.Max(item => item.Definition.Opcode),
            Join + 1,
            1,
            ReadOnlyMemory<byte>.Empty
        );
        var structure = new BeamStructure(
            [],
            [null, ErlangModuleNames.Module, target, Reason],
            [new(1, 2, 1)],
            [],
            header,
            [],
            0
        );

        return new BeamLinkedCode(
            structure,
            new BeamTypeTable(false, null, []),
            instructions,
            [function],
            new Dictionary<int, int> { [Join] = 5 },
            [function],
            null,
            []
        );
    }

    private static void Validate(BeamLinkedCode code)
        => BeamFrameValidation.Validate(
            code,
            code.Functions.Single(),
            new Dictionary<int, BeamReceivePlan>(),
            false,
            _ => throw new InvalidOperationException(Failure)
        );

    private static void Reject(BeamLinkedCode code)
    {
        try
        {
            Validate(code);
            throw new InvalidOperationException(Failure);
        }
        catch (InvalidDataException error) when (error.Message == BeamOnLoadDiagnostics.Frame)
        {
        }
    }

    private static void RejectChange(BeamInstruction replacement)
    {
        BeamLinkedCode code = Fixture();
        var instructions = code.Instructions.ToArray();
        instructions[replacement.Offset] = replacement;
        Reject(code with { Instructions = instructions });
    }

    private static Task AdmitsLiteralThrow()
    {
        foreach (string import in new[] { ErlangModuleNames.Throw, ErlangModuleNames.Exit, ErlangModuleNames.Error })
            Validate(Fixture(import));

        return Task.CompletedTask;
    }

    private static Task RefusesRegisterTransfer()
    {
        // Even a valid initialized Y0 is outside the proof. Y1 exists
        // only on the untrimmed path. No register may move into X0.
        foreach (BeamOperand source in new BeamOperand[] { new(P.Y, 0), new(P.Y, 1), argument })
            RejectChange(Instruction(
                ReasonMove,
                BeamLinkNames.Move,
                source,
                argument
            ));
        foreach (BeamOperand destination in new BeamOperand[] { new(P.Y, 0), new(P.Y, 1), new(P.X, 1) })
            RejectChange(Instruction(
                ReasonMove,
                BeamLinkNames.Move,
                reason,
                destination
            ));

        return Task.CompletedTask;
    }

    private static Task RefusesOtherTails()
    {
        Reject(Fixture(ErlangModuleNames.Length));
        RejectChange(Instruction(
            Location,
            BeamLinkNames.Move,
            reason,
            argument
        ));
        RejectChange(Instruction(
            Location,
            BeamLinkNames.ExternalCall,
            Number(1),
            Number(0)
        ));
        RejectChange(Instruction(Tail, BeamLinkNames.Return));
        RejectChange(Instruction(Tail, BeamOnLoadNames.BadMatch, argument));

        return Task.CompletedTask;
    }

    private static Task ChecksBothFrames()
    {
        // Missing Y0 is invisible after trim. Checking only that incoming
        // path would miss an uninitialized root in the larger frame.
        RejectChange(Instruction(
            1,
            BeamLinkNames.Move,
            argument,
            new(P.Y, 1)
        ));
        RejectChange(Instruction(
            2,
            BeamLinkNames.Move,
            argument,
            new(P.Y, 0)
        ));
        RejectChange(Instruction(
            4,
            BeamGeneralOpcodeNames.Trim,
            Number(1),
            Number(2)
        ));

        return Task.CompletedTask;
    }
}
