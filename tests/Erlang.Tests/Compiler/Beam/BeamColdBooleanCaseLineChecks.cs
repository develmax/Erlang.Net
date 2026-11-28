using System.Reflection;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamColdBooleanCaseLineChecks
{
    internal const string TestName = "compiler/beam/moves-a-cold-boolean-exit-only-with-an-equivalent-line";
    private const string ReadBlock = "ReadColdBooleanCaseBlock";
    private const string BoundaryError = "A cold Boolean failure crossed a line used by the failure.";
    private const string MissingFailureLine = "A cold Boolean selection failure lost its source location.";

    internal static void Run()
    {
        byte[] start = [.. Start(
            1,
            2,
            1,
            1
        ), Return, Label, U(3)];
        byte[] failure = [CaseEnd, X(0), Label, U(4)];
        byte[] last = [Return, EndCode];
        byte[] bare = [.. start, .. failure, .. last];
        byte[] changedLine = [.. start, .. failure, Line, U(1), .. last];
        byte[] explicitLine = [.. start, Line, U(2), .. failure, Line, U(1), .. last];

        if (Find(bare) != 6 || Find(changedLine) is not null || Find(explicitLine) != 7)
        {
            throw new InvalidOperationException(BoundaryError);
        }

        CheckRestoration();
        CheckTupleIdentityReturn();
        CheckAdjacentWait();
    }

    private static void CheckAdjacentWait()
    {
        var compiler = new BeamModuleCompiler("beam_adjacent_wait");
        _ = Call(compiler, "Intern", "waiting");
        byte[] prefix = [.. Start(
            1,
            2,
            1,
            1
        ), IsTuple, F(3), X(0), Return, Label, U(3)];
        byte[] suffix = [ReceiveTimeout, Move, A(2), X(0), Return, EndCode];
        byte[] input = [.. prefix, Label, U(4), WaitTimeout, F(4), I(1), .. suffix];
        byte[] expected = [.. prefix, WaitTimeout, F(3), I(1), .. suffix];
        if (Call(
            compiler,
            "OrderFinalPhysicalLabels",
            (ReadOnlyMemory<byte>)input,
            5
        ) is not ValueTuple<ReadOnlyMemory<byte>, int> result
            || result.Item2 != 4 || !result.Item1.Span.SequenceEqual(expected))
        {
            throw new InvalidOperationException("A wait restart must use the first label at its instruction.");
        }
    }

    private static void CheckTupleIdentityReturn()
    {
        var compiler = new BeamModuleCompiler("beam_tuple_identity_return");
        _ = Call(compiler, "Intern", "ok");
        byte[] input = Fixture(relocated: false);
        if (Place(input) is not ValueTuple<ReadOnlyMemory<byte>, int> result
            || result.Item2 != 7 || !result.Item1.Span.SequenceEqual(Fixture(relocated: true))
            || Place(Fixture(relocated: false, shared: true)) is not null)
        {
            throw new InvalidOperationException("Move only the uniquely owned identity return to its tuple arm.");
        }

        object Place(byte[] code) => Call(
            compiler,
            "PlaceOwnedTupleIdentityReturns",
            (ReadOnlyMemory<byte>)code,
            7
        );

        static byte[] Fixture(bool relocated, bool shared = false)
        {
            int other = relocated ? 5 : 4;
            int failure = relocated ? 6 : 5;
            int identity = relocated ? 4 : 6;
            byte[] identityReturn = [Label, U(identity), Deallocate, U(0), Return];
            byte[] otherUse = shared ? [IsNil, F(identity), X(0)] : [];

            return [
                .. Start(
                    1,
                    2,
                    1,
                    1
                ), Allocate, U(0), U(1),
                SelectTupleArity, X(0), F(failure), ExtendedListOperand, U(4), U(2), F(other), U(3), F(3),
                Label, U(3), LocalCall, U(1), F(2), IsTaggedTuple, F(identity), X(0), U(2), A(2),
                Move, A(2), X(0), Deallocate, U(0), Return,
                .. (relocated ? identityReturn : []),
                Label, U(other), .. otherUse, Deallocate, U(0), Return,
                Label, U(failure), CaseEnd, X(0),
                .. (relocated ? [] : identityReturn),
                EndCode
            ];
        }
    }

    private static void CheckRestoration()
    {
        var compiler = new BeamModuleCompiler("beam_cold_boolean_failure");
        _ = Call(compiler, "Intern", "true");
        _ = Call(compiler, "Intern", "false");
        _ = Call(compiler, "IndexLineLocation", new BeamSourceLocation(null, 10));
        _ = Call(compiler, "IndexLineLocation", new BeamSourceLocation(null, 20));
        var locations = (Dictionary<int, BeamSourceLocation>)typeof(BeamModuleCompiler)
            .GetField("caseFailureLocations", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(compiler)!;
        locations.Add(3, new(null, 20));

        byte[] selection = [
            .. Start(
                1,
                2,
                1,
                1
            ), Line, U(1),
            SelectValue, X(0), F(3), ExtendedListOperand, U(4), A(2), F(4), A(3), F(4),
            Label, U(4), Return, Label, U(3)
        ];
        byte[] expected = [.. selection, Line, U(2), CaseEnd, X(0), EndCode];
        byte[] bare = [.. selection, CaseEnd, X(0), EndCode];
        byte[] uncheckedFallthrough = [
            .. selection, CaseEnd, X(0), Label, U(5), BadMatch, X(0), EndCode
        ];
        if (Restore(bare) is not { } restored || !restored.AsSpan().SequenceEqual(expected)
            || Restore(expected) is not null || Restore(uncheckedFallthrough) is not null)
        {
            throw new InvalidOperationException(MissingFailureLine);
        }

        locations.Remove(3);
        locations.Add(4, new(null, 20));
        _ = Call(compiler, "ComposeEmittedPhysicalLabels", new[] { 0, 1, 2, 4, 3, 5 });
        if (Restore(bare) is not { } relocated || !relocated.AsSpan().SequenceEqual(expected))
        {
            throw new InvalidOperationException(MissingFailureLine);
        }

        byte[]? Restore(byte[] code) => Call(
            compiler,
            "RestoreColdCaseFailureLines",
            (ReadOnlyMemory<byte>)code,
            6
        ) as byte[];
    }

    private static int? Find(byte[] bytes)
    {
        ReadOnlyMemory<byte> code = bytes;
        object header = New(
            "BeamCodeHeader",
            0,
            MinimumHighestOpcode,
            5,
            1,
            code
        );
        object body = Call(
            Type("BeamInstructionReader"),
            "Read",
            header,
            2,
            0,
            null,
            null
        );
        int last = ((System.Collections.IEnumerable)body).Cast<object>().Count() - 1;

        return Call(
            typeof(BeamModuleCompiler),
            ReadBlock,
            body,
            4,
            last,
            last
        ) as int?;
    }
}
