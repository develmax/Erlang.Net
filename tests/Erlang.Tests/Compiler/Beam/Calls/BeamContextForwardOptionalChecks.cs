using static Erlang.Tests.LibrarySelectionHostData;

namespace Erlang.Tests;

internal static class BeamContextForwardOptionalChecks
{
    internal static async Task OptionalAndRequired()
    {
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (bool required in new[] { false, true })
        {
            BeamModule module = BeamModule.Prepare(BeamContextForwardOptionalBytes.Image(required: required));
            Require(module.Supports(BeamOpcodeEdgeNames.Run, 1));
            BitString source = new([1, 127, 255]);
            Require((await actor.InvokeAsync(context => module.Invoke(context, BeamOpcodeEdgeNames.Run, source).AsTask())).Equals(source));
        }
        BeamModule ordinary = BeamModule.Prepare(BeamContextForwardOptionalBytes.Image(contextArgument: false));
        BitString bytes = new([3, 4]);
        Require((await actor.InvokeAsync(context => ordinary.Invoke(context, BeamOpcodeEdgeNames.Run, bytes).AsTask())).Equals(bytes));
    }

    internal static Task Refusals()
    {
        foreach (byte[] image in new[] {
            BeamContextForwardOptionalBytes.Image(required: true, contextArgument: false),
            BeamContextForwardOptionalBytes.Image(missingRoot: true),
            BeamContextForwardOptionalBytes.Image(overwriteX: true),
            BeamContextForwardOptionalBytes.Image(positionArgument: true),
            BeamContextForwardOptionalBytes.Image(nativeEscape: true),
            BeamContextForwardOptionalBytes.Image(cycle: true) })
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
            Require(refused);
        }

        return Task.CompletedTask;
    }
}
