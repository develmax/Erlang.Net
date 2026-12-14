using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamSharedFallthroughTailChecks
{
    internal const string TestName = "compiler/beam/folds-call-fallthrough-into-shared-return";
    private const string IncorrectCode = "The call or another predecessor lost its return path.";

    internal static Task Run()
    {
        byte[] original = Fixture(framed: true);
        byte[] expected = Fixture(framed: true, tail: true);
        if (Rewrite(original) is not { } actual || !actual.SequenceEqual(expected)
            || Rewrite(actual) is not null
            || Rewrite(Fixture(framed: false)) is not { } frameless
            || !frameless.SequenceEqual(Fixture(framed: false, tail: true))
            || Rewrite(Fixture(framed: true, subsequentWork: true)) is not null)
        {
            throw new InvalidOperationException(IncorrectCode);
        }

        // The Y copy survives, but its original X register is
        // overwritten before the second argument is installed.
        byte[] rotate =
        [
            .. Start(
                1,
                2,
                2,
                2
            ),
            Allocate, U(1), U(2),
            Move, X(0), Y(0),
            Move, X(1), X(0),
            Move, Y(0), X(1),
            ExternalCall, U(2), U(0),
            Deallocate, U(1), Return, EndCode
        ];
        if (Rewrite(rotate, "PreferEntryArgumentRegisters") is not null)
        {
            throw new InvalidOperationException(IncorrectCode);
        }

        return Task.CompletedTask;
    }

    private static byte[] Fixture(bool framed, bool tail = false, bool subsequentWork = false)
    {
        byte[] enter = framed ? [Allocate, U(1), U(1), InitYRegisters, ExtendedListOperand, U(1), Y(0)] : [];
        byte[] call = !tail ? [ExternalCall, U(1), U(0)]
            : framed ? [TailExternalCallWithFrame, U(1), U(0), U(1)] : [TailExternalCall, U(1), U(0)];
        byte[] leave = framed ? [Deallocate, U(1)] : [];
        byte[] work = subsequentWork ? [Move, A(7), X(0)] : [];

        return
        [
            .. Start(
                1,
                2,
                2,
                1
            ),
            .. enter, ExactEqualTest, F(3), X(0), A(7),
            .. call, Label, U(3), .. work, .. leave, Return, EndCode
        ];
    }

    private static byte[]? Rewrite(byte[] code, string pass = "FoldTerminalCalls")
    {
        object header = New(
            "BeamCodeHeader",
            0,
            169,
            4,
            1,
            (ReadOnlyMemory<byte>)code
        );
        object instructions = Call(
            Type("BeamInstructionReader"),
            "Read",
            header,
            8,
            0,
            null,
            null
        );

        return (byte[]?)Call(
            typeof(BeamModuleCompiler),
            pass,
            (ReadOnlyMemory<byte>)code,
            instructions
        );
    }
}
