using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamTransientOutgoingSlotChecks
{
    internal const string TestName = "compiler/beam/compacts-fully-transient-outgoing-slots";
    private const string Pass = "CompactTransientOutgoingSlots";
    private const string InvalidLayout = "Compaction must preserve outgoing values and shrink the entire frame owner.";

    internal static Task Run()
    {
        var compiler = new BeamModuleCompiler("beam_transient_outgoing_slot");
        if (Rewrite(compiler, Fixture()) is not { } output
            || !output.SequenceEqual(Fixture(compact: true))
            || Rewrite(compiler, output) is not null
            || Rewrite(compiler, Fixture(intervening: [Move, X(1), X(2)])) is not null
            || Rewrite(compiler, Fixture(intervening: [TestHeap, U(2), U(1)])) is not null
            || Rewrite(compiler, Fixture(intervening: [Label, U(4)])) is not null
            || Rewrite(compiler, Fixture(fallbackUsesSlot: true)) is not null
            || Rewrite(compiler, Fixture(trim: true)) is not null)
        {
            throw new InvalidOperationException(InvalidLayout);
        }

        if (Rewrite(compiler, IndependentFrame()) is not { } owned
            || !owned.SequenceEqual(IndependentFrame(compact: true))
            || Rewrite(compiler, IndependentFrame(fallbackReadsSlot: true)) is not null)
        {
            throw new InvalidOperationException(InvalidLayout);
        }

        if (Rewrite(compiler, SendFrame()) is not { } sent
            || !sent.SequenceEqual(SendFrame(compact: true))
            || Rewrite(compiler, SendFrame(readsSavedAfterSend: true)) is not null)
        {
            throw new InvalidOperationException(InvalidLayout);
        }

        if (Rewrite(compiler, ProjectedTail()) is not { } projected
            || !projected.SequenceEqual(ProjectedTail(compact: true))
            || Rewrite(compiler, ProjectedTail(checkBothFields: false)) is not null
            || Rewrite(compiler, ProjectedTail(duplicateInput: true)) is not null
            || Rewrite(compiler, ProjectedTail(heapCheck: true)) is not null)
        {
            throw new InvalidOperationException(InvalidLayout);
        }

        if (Rewrite(compiler, RotatingProjections()) is not { } rotated
            || !rotated.SequenceEqual(RotatingProjections(compact: true))
            || Rewrite(compiler, RotatingProjections(overwritesCarrier: true)) is not null)
        {
            throw new InvalidOperationException(InvalidLayout);
        }

        if (Rewrite(compiler, ListRootWithWait()) is not { } constructed
            || !constructed.SequenceEqual(ListRootWithWait(compact: true))
            || Rewrite(compiler, ListRootWithWait(fallbackUsesSlot: true)) is not null
            || Rewrite(compiler, ListRootWithWait(skipFirstRoot: true)) is not null)
        {
            throw new InvalidOperationException(InvalidLayout);
        }

        if (SeparateWait(compiler, CheckedWait()) is not { } separated
            || !separated.SequenceEqual(CheckedWait(separate: true))
            || SeparateWait(compiler, CheckedWait(clobbersOldValue: true)) is not null)
        {
            throw new InvalidOperationException("The checked call result and the value carried through the wait need separate homes.");
        }

        return Task.CompletedTask;
    }

    private static byte[] ProjectedTail(
        bool compact = false,
        bool checkBothFields = true,
        bool duplicateInput = false,
        bool heapCheck = false
    )
    {
        byte[] setup =
        [
            .. Start(
                1,
                2,
                1,
                3
            ),
            IsTuple, F(3), X(0),
            TestArity, F(3), X(0), U(checkBothFields ? 2 : 1)
        ];
        byte[] fallback = [Label, U(3), Return, EndCode];
        if (compact)
        {
            return
            [
                .. setup,
                GetTupleElement, X(0), U(0), X(3),
                GetTupleElement, X(0), U(1), X(0),
                Swap, X(3), X(1), Swap, X(2), X(3), Swap, X(0), X(2),
                TailLocalCall, U(4), F(2), .. fallback
            ];
        }

        byte[] barrier = heapCheck ? [TestHeap, U(2), U(4)] : [];

        return
        [
            .. setup,
            Allocate, U(3), U(3), InitYRegisters, ExtendedListOperand, U(1), Y(2),
            Move, X(1), Y(0), Move, X(duplicateInput ? 1 : 2), X(3), Move, X(0), Y(2),
            GetTupleElement, Y(2), U(0), Y(1),
            GetTupleElement, Y(2), U(1), X(2),
            .. barrier,
            Move, Y(1), X(1), Move, Y(0), X(0),
            TailLocalCallWithFrame, U(4), F(2), U(3), .. fallback
        ];
    }

    private static byte[]? SeparateWait(BeamModuleCompiler compiler, byte[] instructions) =>
        (byte[]?)Call(
            compiler,
            "SeparateCheckedWaitFrame",
            (ReadOnlyMemory<byte>)instructions,
            5
        );

    private static byte[] SendFrame(bool compact = false, bool readsSavedAfterSend = false)
    {
        byte width = U(compact ? 1 : 2);
        byte[] clear = compact ? [] : [InitYRegisters, ExtendedListOperand, U(1), Y(1)];
        byte[] arguments = compact ? [Move, X(0), X(1), Move, Y(0), X(0)]
            : [Move, X(0), Y(1), Move, Y(0), X(0), Move, Y(1), X(1)];
        byte source = Y(readsSavedAfterSend ? 1 : 0);

        return
        [
            .. Start(
                1,
                2,
                1,
                2
            ), Allocate, width, U(2), .. clear, Move, X(1), Y(0),
            .. arguments, Send, Move, source, X(0), Deallocate, width, Return, EndCode
        ];
    }

    private static byte[] CheckedWait(bool separate = false, bool clobbersOldValue = false)
    {
        byte original = Y(separate ? 1 : 0);
        byte width = U(separate ? 2 : 1);
        byte[] initial = separate ? [InitYRegisters, ExtendedListOperand, U(1), Y(0)] : [];
        byte[] speculate = separate ? [Move, X(0), Y(0)] : [];
        byte[] moveResult = separate ? [Move, Y(0), Y(1), TrimFrame, U(1), U(1)] : [Move, X(0), Y(0)];
        byte[] fallback = clobbersOldValue ? [Move, A(1), original] : [];

        return [
            .. Start(
                1,
                2,
                1,
                1
            ), Allocate, width, U(1), .. initial, Move, X(0), original,
            LocalCall, U(1), F(2), .. speculate, IsPid, F(3), X(0), .. moveResult,
            LocalCall, U(1), F(2), Move, Y(0), X(0), Deallocate, U(1), Return,
            Label, U(3), WaitTimeout, F(3), I(1), ReceiveTimeout, .. fallback,
            Move, original, X(0), TailLocalCallWithFrame, U(1), F(2), width, EndCode
        ];
    }

    private static byte[] ListRootWithWait(bool compact = false, bool fallbackUsesSlot = false, bool skipFirstRoot = false)
    {
        byte width = U(compact ? 0 : 1);
        byte[] initial = compact ? [] : [InitYRegisters, ExtendedListOperand, U(1), Y(0)];
        byte[] save = compact ? [] : skipFirstRoot ? [Move, X(0), X(1), Move, X(1), Y(0)] : [Move, X(0), Y(0)];
        byte[] fallback = fallbackUsesSlot ? [Move, Y(0), X(0)] : [];

        return [
            .. Start(
                1,
                2,
                1,
                1
            ), Allocate, width, U(1), .. initial,
            LocalCall, U(1), F(2), IsPid, F(3), X(0), .. save,
            TestHeap, U(2), U(compact ? 1 : 0), PutList, compact ? X(0) : Y(0), A(0), X(1),
            TailLocalCallWithFrame, U(2), F(2), width,
            Label, U(3), WaitTimeout, F(3), I(1), ReceiveTimeout, .. fallback,
            TailLocalCallWithFrame, U(fallbackUsesSlot ? 1 : 0), F(2), width, EndCode
        ];
    }

    private static byte[] RotatingProjections(bool compact = false, bool overwritesCarrier = false)
    {
        byte width = U(compact ? 0 : 1);
        byte[] clear = compact ? [] : [InitYRegisters, ExtendedListOperand, U(1), Y(0)];
        byte[] projections = compact
            ? [
                GetTupleElement, X(0), U(0), X(1),
                GetTupleElement, X(0), U(1), X(2),
                GetTupleElement, X(0), U(2), X(0), Swap, X(2), X(1), Swap, X(0), X(2)
            ]
            : [
                GetTupleElement, X(0), U(0), Y(0),
                GetTupleElement, X(0), U(1), X(1),
                GetTupleElement, X(0), U(2), overwritesCarrier ? X(0) : X(2),
                Move, Y(0), X(0)
            ];

        return [
            .. Start(
                1,
                2,
                1,
                2
            ),
            Allocate, width, U(2), .. clear,
            IsTuple, F(3), X(0), TestArity, F(3), X(0), U(3), .. projections,
            LocalCall, U(3), F(2), Deallocate, width, Return,
            Label, U(3), Deallocate, width, Return, EndCode
        ];
    }

    private static byte[] IndependentFrame(bool compact = false, bool fallbackReadsSlot = false)
    {
        byte width = U(compact ? 1 : 2);
        byte retained = Y(compact ? 0 : 1);
        byte field = compact ? X(1) : Y(0);
        byte[] deadSave = compact ? [] : [Move, X(1), Y(0)];
        byte[] reload = compact ? [] : [Move, Y(0), X(1)];
        byte[] clears = compact ? [U(1), retained] : [U(2), Y(0), retained];
        byte[] fallback = fallbackReadsSlot
            ? [Move, retained, X(1), Move, Y(0), X(0)]
            : [Move, retained, X(0)];

        return [
            .. Start(
                1,
                2,
                1,
                2
            ),
            IsNil, F(3), X(0), Allocate, U(0), U(2), Deallocate, U(0), Return,
            Label, U(3), Allocate, width, U(2), .. deadSave,
            InitYRegisters, ExtendedListOperand, U(1), retained,
            LocalCall, U(1), F(2), IsTuple, F(4), X(0), TestArity, F(4), X(0), U(3),
            GetTupleElement, X(0), U(0), retained,
            GetTupleElement, X(0), U(1), field,
            GetTupleElement, X(0), U(2), X(2), .. reload, Move, retained, X(0),
            InitYRegisters, ExtendedListOperand, .. clears,
            LocalCall, U(3), F(2), Deallocate, width, Return,
            Label, U(4), .. fallback, Deallocate, width, Return, EndCode
        ];
    }

    private static byte[]? Rewrite(BeamModuleCompiler compiler, byte[] bytes) =>
        (byte[]?)Call(
            compiler,
            Pass,
            new ReadOnlyMemory<byte>(bytes),
            5
        );

    private static byte[] Fixture(
        bool compact = false,
        byte[]? intervening = null,
        bool fallbackUsesSlot = false,
        bool trim = false
    )
    {
        byte width = U(compact ? 1 : 2);
        byte target = compact ? X(1) : Y(1);
        byte[] initial = compact ? [] : [InitYRegisters, ExtendedListOperand, U(1), Y(1)];
        byte[] reload = compact ? [] : [Move, Y(1), X(1)];
        byte[] fallback = fallbackUsesSlot ? [Move, Y(1), X(0)] : [];
        byte[] deallocate = trim ? [TrimFrame, U(1), U(1), Deallocate, U(1)] : [Deallocate, width];

        return
        [
            .. Start(
                1,
                2,
                1,
                2
            ), Allocate, width, U(2),
            Move, X(1), Y(0), .. initial,
            Move, X(0), target, .. (intervening ?? []), Move, Y(0), X(0), .. reload,
            DynamicApply, U(0),
            IsTuple, F(3), X(0),
            TestArity, F(3), X(0), U(1),
            GetTupleElement, X(0), U(0), target, Move, Y(0), X(0), .. reload,
            ExternalCall, U(2), U(0), .. deallocate, Return,
            Label, U(3), .. fallback, Deallocate, width, Return, EndCode
        ];
    }
}
