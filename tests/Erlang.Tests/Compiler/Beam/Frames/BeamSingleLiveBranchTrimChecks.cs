using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamSingleLiveBranchTrimChecks
{
    internal const string TestName = "compiler/beam/trims-owned-branch-with-one-retained-result";
    private const string MissingTrim = "Expected the final branch call to retain only its saved result on the stack.";
    private const string InvalidTrim = "A branch trim changed a live higher slot or a join with distinct frame owners.";
    private const string ConstructorInput = "Reuse a framed constructor input only while its original X register is live.";
    private const byte X0 = 0x03;
    private const byte X1 = 0x13;
    private const byte X2 = 0x23;
    private const byte Y0 = 0x04;
    private const byte Y1 = 0x14;
    private const byte Y2 = 0x24;
    private const byte Y4 = 0x44;
    private const byte AtomOne = 0x12;
    private const byte LabelOne = 0x10;
    private const byte LabelThree = 0x30;
    private const byte LabelFour = 0x40;
    private const byte TargetOne = 0x15;
    private const byte TargetThree = 0x35;
    private const byte TargetFour = 0x45;
    private const byte One = 0x10;
    private const byte Two = 0x20;
    private const byte Three = 0x30;
    private const byte Four = 0x40;
    private const byte Five = 0x50;

    internal static Task Run()
    {
        byte[] frame = [Allocate, Two, Two, InitYRegisters, ExtendedListOperand, One, Y0, Move, X1, Y1];
        byte[] branch = [IsNil, TargetThree, X0, Jump, TargetThree, Label, LabelThree];
        byte[] saveAndLoad = [Move, X0, Y0, Move, Y1, X0];
        byte[] call = [Line, One, LocalCall, One, TargetOne];
        byte[] output = [Move, Y0, X0, Deallocate, Two, Return, EndCode];
        byte[] candidate = [Label, LabelOne, .. frame, .. branch, .. saveAndLoad, .. call, .. output];
        byte[] expected =
        [
            Label, LabelOne, .. frame, .. branch, .. saveAndLoad,
            Move, Y0, Y1, TrimFrame, One, One,
            .. call, Move, Y0, X0, Deallocate, One, Return, EndCode
        ];
        if (Rewrite(candidate) is not { } optimized || !optimized.AsSpan().SequenceEqual(expected))
        {
            throw new InvalidOperationException(MissingTrim);
        }

        byte[] keepsHigher =
        [
            Label, LabelOne, .. frame, .. branch, .. saveAndLoad, .. call,
            Move, Y1, X0, Deallocate, Two, Return, EndCode
        ];
        byte[] distinctOwners =
        [
            Label, LabelOne, IsNil, TargetThree, X0, .. frame, Jump, TargetFour,
            Label, LabelThree, .. frame, Label, LabelFour,
            .. saveAndLoad, .. call, .. output
        ];
        if (Rewrite(keepsHigher) is not null || Rewrite(distinctOwners) is not null)
        {
            throw new InvalidOperationException(InvalidTrim);
        }

        CheckRetainedTop(
            Three,
            Two,
            Y2,
            Y0
        );
        CheckRetainedTop(
            Five,
            Four,
            Y4,
            Y1
        );
        CheckIndependentCalls();
        CheckProjectedClosureArguments();
        CheckConstructorInputs();

        return Task.CompletedTask;
    }

    private static void CheckIndependentCalls()
    {
        byte[] entry = [
            Label, LabelOne, IsNil, TargetThree, X0, Return, Label, LabelThree,
            Allocate, Three, Three, Move, X0, Y0, Move, X1, Y1, Move, X2, Y2,
            LocalCall, One, TargetOne, TestHeap, Three, 0, PutTuple, X1, ExtendedListOperand, Two, Y0, Y1
        ];
        byte[] remaining = [Move, Y2, X0, Line, One, LocalCall, Two, TargetOne, Move, Y2, X0, Deallocate, Three, Return, EndCode];
        byte[] expected = [
            .. entry, TrimFrame, Two, One, Move, Y0, X0, Line, One, LocalCall, Two, TargetOne,
            Move, Y0, X0, Deallocate, One, Return, EndCode
        ];
        byte[] livePrefix = [
            .. entry, .. remaining.AsSpan(0, 8),
            TestHeap, Four, 0, PutTuple, X0, ExtendedListOperand, Three, Y0, Y1, Y2,
            Deallocate, Three, Return, EndCode
        ];
        byte[] joined = [
            .. entry, Jump, TargetFour, Label, LabelFour, .. remaining
        ];
        if (Rewrite([.. entry, .. remaining], "TrimIndependentCallFrames") is not { } compacted
            || !compacted.AsSpan().SequenceEqual(expected))
        {
            throw new InvalidOperationException(MissingTrim);
        }

        if (Rewrite(livePrefix, "TrimIndependentCallFrames") is not null
            || Rewrite(joined, "TrimIndependentCallFrames") is not null)
        {
            throw new InvalidOperationException(InvalidTrim);
        }
    }

    private static void CheckProjectedClosureArguments()
    {
        byte[] branch = [Label, LabelOne, IsNil, TargetThree, X0, Return, Label, LabelThree];
        byte[] capsule = [0x37, Three, 0, One, One, 0, Two, One];
        byte[] returning = [Line, One, LocalCall, Two, TargetOne, Deallocate];
        byte[] source = [
            .. branch, Allocate, Three, Two,
            InitYRegisters, ExtendedListOperand, One, Y2,
            GetTupleElement, X0, One, Y1, GetTupleElement, X0, Two, Y0,
            TestHeap, .. capsule, 0, MakeFun, 0, Y2, ExtendedListOperand, One, Y0,
            Move, Y1, X1, Move, Y2, X0, .. returning, Three, Return, EndCode
        ];
        byte[] expected = [
            .. branch, AllocateHeap, 0, .. capsule, One,
            GetTupleElement, X0, Two, X1, MakeFun, 0, X1, ExtendedListOperand, One, X1,
            GetTupleElement, X0, One, X0, Swap, X0, X1, .. returning, 0, Return, EndCode
        ];
        byte[] retained = [.. source.AsSpan(0, source.Length - 4), Move, Y1, X0, Deallocate, Three, Return, EndCode];
        if (Rewrite(source, "ScheduleProjectedClosureCall") is not { } compacted
            || !compacted.AsSpan().SequenceEqual(expected) || Rewrite(retained, "ScheduleProjectedClosureCall") is not null)
        {
            throw new InvalidOperationException(InvalidTrim);
        }
    }

    private static void CheckConstructorInputs()
    {
        byte[] save = [Label, LabelOne, AllocateHeap, One, Two, Two, Move, X1, Y0];
        byte[] lookup = [BifOne, 0x05, 0, AtomOne, X0];
        byte[] suffix = [
            0x02, X2, LocalCall, Three, TargetOne, Move, Y0, X0, Deallocate, One, Return, EndCode
        ];
        byte[] input = [.. save, .. lookup, PutList, Y0, .. suffix];
        byte[] expected = [.. save, .. lookup, PutList, X1, .. suffix];
        byte[] collected = [.. save, .. lookup, TestHeap, Two, One, PutList, Y0, .. suffix];
        byte[] overwritten = [.. save, .. lookup.AsSpan(0, lookup.Length - 1), X1, PutList, Y0, .. suffix];
        if (Rewrite(input, "ReusePreCallConstructorInputs") is not { } output
            || !output.AsSpan().SequenceEqual(expected) || Rewrite(collected, "ReusePreCallConstructorInputs") is not null
            || Rewrite(overwritten, "ReusePreCallConstructorInputs") is not null)
        {
            throw new InvalidOperationException(ConstructorInput);
        }
    }

    private static void CheckRetainedTop(
        byte width,
        byte removed,
        byte saved,
        byte argument
    )
    {
        byte[] initial =
        [
            Label, LabelOne, Allocate, width, Two,
            Move, X1, argument, InitYRegisters, ExtendedListOperand, One, saved,
            LocalCall, One, TargetOne,
            ExactEqualTest, TargetThree, X0, AtomOne,
            Move, argument, X0, Deallocate, width, Return, Label, LabelThree
        ];
        byte[] prepare = [Move, X0, saved, Move, argument, X0];
        byte[] call = [Line, One, LocalCall, One, TargetOne];
        byte[] source =
        [
            .. initial, .. prepare, .. call, Move, saved, X0, Deallocate, width, Return, EndCode
        ];
        byte[] expected =
        [
            .. initial, .. prepare, TrimFrame, removed, One, .. call,
            Move, Y0, X0, Deallocate, One, Return, EndCode
        ];
        if (Rewrite(source) is not { } optimized || !optimized.AsSpan().SequenceEqual(expected))
        {
            throw new InvalidOperationException(MissingTrim);
        }

        byte[] readsOtherSlot =
        [
            .. initial, .. prepare, .. call, Move, argument, X0, Deallocate, width, Return, EndCode
        ];
        byte[] usesSavedAsArgument =
        [
            .. initial, Move, X0, saved, Move, saved, X0, .. call,
            Move, saved, X0, Deallocate, width, Return, EndCode
        ];
        if (Rewrite(readsOtherSlot) is not null || Rewrite(usesSavedAsArgument) is not null)
        {
            throw new InvalidOperationException(InvalidTrim);
        }
    }

    private static byte[]? Rewrite(byte[] source, string method = "TrimStackBetweenCalls")
    {
        var compiler = new BeamModuleCompiler("beam_single_live_branch");
        _ = Call(compiler, "Intern", "ok");

        return (byte[]?)Call(
            compiler,
            method,
            new ReadOnlyMemory<byte>(source),
            5
        );
    }
}
