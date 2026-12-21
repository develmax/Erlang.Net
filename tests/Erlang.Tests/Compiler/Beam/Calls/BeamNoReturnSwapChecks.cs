using Erlang;

namespace Erlang.Tests;

internal static class BeamNoReturnSwapChecks
{
    internal static async Task Execution()
    {
        BeamModule module = BeamModule.Prepare(BeamNoReturnSwapBytes.Image());
        BeamBinaryHostAccess.Require(module.Supports(BeamOpcodeEdgeNames.Run, 1));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term value = await actor.InvokeAsync(context => module.Invoke(context, BeamOpcodeEdgeNames.Run, Nil.Value).AsTask());
        BeamBinaryHostAccess.Require(value.Equals(Term.A(BeamOpcodeEdgeNames.Marker)));
    }

    internal static Task Refusals()
    {
        foreach (var (image, failure) in new[] {
            (BeamNoReturnSwapBytes.Image(returning: true), BeamNoReturnSwapNames.Returning),
            (BeamNoReturnSwapBytes.Image(uninitialized: true), BeamNoReturnSwapNames.Uninitialized),
            (BeamNoReturnSwapBytes.Image(unknown: true), BeamNoReturnSwapNames.Unknown) })
        {
            bool refused;
            try
            {
                refused = !BeamModule.Prepare(image).Supports(BeamOpcodeEdgeNames.Run, 1);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException)
            {
                refused = true;
            }
            if (!refused)
                throw new InvalidOperationException(failure);
        }

        return Task.CompletedTask;
    }
}
