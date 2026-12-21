using Erlang;
using static Erlang.Tests.ComparisonFrameNames;

namespace Erlang.Tests;

internal static class ComparisonFrameChecks
{
    internal static Task Uninitialized() => Refuse(UninitializedImage);

    internal static Task Opaque() => Refuse(OpaqueImage);

    internal static Task Roots() => Refuse(RootsImage);

    internal static Task Failable() => Refuse(FailableImage);

    internal static Task Destination() => Refuse(DestinationImage);

    private static async Task Refuse(string name)
    {
        await using var runtime = new ProcessRuntime();
        bool refused = false;
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunOutsideAsync(
            runtime,
            (registry, scope) =>
        {
            try
            {
                scope.Prepare(() => registry.PrepareBeam(ComparisonOriginalChecks.Read(name), new BeamDependencySelection(ComparisonOriginalNames.Imports)));
            }
            catch (InvalidDataException error) when (error.Message == FrameDiagnostic)
            {
                refused = true;
            }

            return ValueTask.CompletedTask;

        }
        );
        ComparisonOriginalChecks.Require(refused);
    }
}
