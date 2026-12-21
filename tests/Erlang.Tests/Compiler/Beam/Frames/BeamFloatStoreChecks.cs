using Erlang;
using static Erlang.Tests.BeamFloatStoreNames;

namespace Erlang.Tests;

internal static class BeamFloatStoreChecks
{
    internal static Task Store() => Accept(BeamFloatStoreBytes.Store());

    internal static Task Trim() => Accept(BeamFloatStoreBytes.Store(trim: true));

    internal static Task GcRoots() => Refuse(BeamFloatStoreBytes.Store(gcBeforeFilled: true));

    internal static Task UninitializedRead() => Refuse(BeamFloatStoreBytes.Store(readBeforeFilled: true));

    internal static Task UninitializedFloat() => Refuse(BeamFloatStoreBytes.Store(invalidFloat: true));

    internal static Task DestinationBounds() => Refuse(BeamFloatStoreBytes.Store(invalidDestination: true));

    internal static Task HandlerOwnership() => Refuse(BeamFloatStoreBytes.Store(overwriteHandler: true));

    private static Task Refuse(byte[] image)
    {
        bool refused = false;
        try
        {
            refused = !BeamModule.Prepare(image).Supports(BeamOpcodeEdgeNames.Run, 0);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            refused = true;
        }
        Require(refused);

        return Task.CompletedTask;
    }

    private static async Task Accept(byte[] image)
    {
        BeamModule module = BeamModule.Prepare(image);
        Require(module.Supports(BeamOpcodeEdgeNames.Run, 0));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term result = await module.Invoke(context, BeamOpcodeEdgeNames.Run);
            Require(result is FloatTerm number && number.Value == 2.0);

            return true;
        }).WaitAsync(Deadline);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }
}
