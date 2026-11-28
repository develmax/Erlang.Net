using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamRetiredRecordTailSlotChecks
{
    internal const string TestName = "compiler/beam/reuses-a-retired-record-slot-before-partial-trim";
    private const string WrongLayout = "The last checked projection, alternate failure, or trimmed frame lost its owner.";

    internal static Task Run()
    {
        var compiler = new BeamModuleCompiler("beam_retired_record_tail");
        _ = Call(compiler, "Intern", "fixture");
        _ = Call(compiler, "Intern", "record_tag");
        byte[] original = Image(compact: false);
        if (Rewrite(compiler, original) is not { } compact || !compact.SequenceEqual(Image(compact: true))
            || Rewrite(compiler, Image(compact: false, alternateEntry: true)) is not null
            || Rewrite(compiler, Image(compact: false, carrierStillLive: true)) is not null
            || Rewrite(compiler, compact) is not null)
        {
            throw new InvalidOperationException(WrongLayout);
        }

        return Task.CompletedTask;
    }

    private static byte[] Image(bool compact, bool alternateEntry = false, bool carrierStillLive = false)
    {
        int width = compact ? 3 : 4;
        int carrier = width - 1;
        int first = compact ? 0 : 1;
        int last = compact ? carrier : 0;
        byte[] initial = compact
            ? [InitYRegisters, ExtendedListOperand, U(2), Y(0), Y(1)]
            : [InitYRegisters, ExtendedListOperand, U(3), Y(0), Y(1), Y(2)];
        byte[] alternate = alternateEntry ? [IsTuple, F(3), X(0)] : [];
        byte[] preserve = carrierStillLive ? [Move, Y(carrier), X(1)] : [];

        return
        [
            .. Start(
                1,
                2,
                2,
                1
            ),
            Allocate, U(width), U(1), .. initial, Move, X(0), Y(carrier),
            .. alternate, IsTaggedTuple, F(4), Y(carrier), U(3), A(2),
            GetTupleElement, Y(carrier), U(1), Y(first),
            GetTupleElement, Y(carrier), U(2), Y(last),
            IsMap, F(3), Y(first), Label, U(3),
            Move, Y(last), X(0), .. preserve,
            Line, U(1), ExternalCall, U(1), U(0),
            Move, X(0), Y(carrier), TrimFrame, U(width - 1), U(1),
            Line, U(2), ExternalCall, U(1), U(1),
            Move, Y(0), X(0), Deallocate, U(1), Return,
            Label, U(4), Move, Y(carrier), X(0), Deallocate, U(width), Return, EndCode
        ];
    }

    private static byte[]? Rewrite(BeamModuleCompiler compiler, byte[] code) => (byte[]?)Call(
        compiler,
        "CoalesceRetiredRecordTailSlots",
        (ReadOnlyMemory<byte>)code,
        5
    );
}
