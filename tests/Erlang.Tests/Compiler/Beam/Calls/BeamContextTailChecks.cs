namespace Erlang.Tests;

internal static class BeamContextTailChecks
{
    internal static async Task Transport()
    {
        BeamModule module = BeamModule.Prepare(BeamContextTailBytes.Image());
        BeamBinaryHostAccess.Require(module.Supports(BeamOpcodeEdgeNames.Run, 1));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (byte[] bytes in new byte[][] { [], [1], [0, 127, 255] })
        {
            BitString source = new(bytes);
            Term actual = await actor.InvokeAsync(context => module.Invoke(
                context, BeamOpcodeEdgeNames.Run, source).AsTask());
            BeamBinaryHostAccess.Require(actual.Equals(source));
        }
    }

    internal static Task Refusals()
    {
        foreach (byte[] image in new[] {
            BeamContextTailBytes.Image(contextArgument: false),
            BeamContextTailBytes.Image(overwrite: true),
            BeamContextTailBytes.Image(duplicate: true),
            BeamContextTailBytes.Image(position: true),
            BeamContextTailBytes.Image(cycle: true) })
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
            BeamBinaryHostAccess.Require(refused);
        }

        return Task.CompletedTask;
    }
}
