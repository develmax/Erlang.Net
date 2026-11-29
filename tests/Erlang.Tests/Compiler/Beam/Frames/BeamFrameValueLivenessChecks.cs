using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamFrameValueLivenessChecks
{
    internal const string TestName = "compiler/beam/saves-source-values-used-after-register-clobbers";
    private const string WrongSavedValues = "The frame must save exactly the defining values used after an X-register clobber.";
    private const string WrongYSlots = "Frame slots must reuse expired intervals and reverse the numbering of the pool.";

    internal static Task Run()
    {
        BeamFrameValueLiveness.Operation[] operations =
        [
            new([0], 4, ClobbersXRegisters: true),
            new([4, 1], 5, ClobbersXRegisters: true),
            new([4, 5, 2], 6, ClobbersXRegisters: false),
            new([6], null, ClobbersXRegisters: false)
        ];
        var saved = BeamFrameValueLiveness.FindSavedValues([0, 1, 2, 3], operations);
        var noSaved = BeamFrameValueLiveness.FindSavedValues(
            [0],
            [
                new([0], 1, ClobbersXRegisters: true),
                new([1], null, ClobbersXRegisters: false)
            ]
        );
        if (!saved.SetEquals([1, 2, 4]) || noSaved.Count != 0)
        {
            throw new InvalidOperationException(WrongSavedValues);
        }

        var (width, homes) = BeamFrameValueLiveness.AllocateYSlots([new(8, 5, 7), new(3, 0, 6), new(2, 0, 5)]);
        if (width != 2 || homes[2] != 1 || homes[3] != 0 || homes[8] != 1)
        {
            throw new InvalidOperationException(WrongYSlots);
        }

        var (branchedWidth, branchedHomes) = BeamFrameValueLiveness.AllocateBranchedYSlots(
            [new(0, 0, 2), new(0, 5, 8), new(1, 2, 5), new(2, 4, 6)]
        );
        if (branchedWidth != 2 || branchedHomes[0] != 1 || branchedHomes[1] != 1 || branchedHomes[2] != 0)
        {
            throw new InvalidOperationException(WrongYSlots);
        }

        return Task.CompletedTask;
    }
}
