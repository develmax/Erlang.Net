using Erlang;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamPassProbe
{
    private const string WrongResult = "The compiled Erlang case did not satisfy its positive and rejection controls.";

    // Both the entire deterministic OTP image and the observable cases must agree.
    internal static async Task Verify(
        string module,
        string source,
        string expected,
        params string[] dependencies
    )
    {
        byte[] bytes = CodeGeneration.CompileBeamModule(source, module + ".erl");
        BeamOtpImageChecks.Require(bytes, expected);
        var image = BeamModule.Prepare(bytes, new BeamDependencySelection(dependencies));
        await using var runtime = dependencies.Contains("lists", StringComparer.Ordinal)
            ? await ProcessRuntime.CreateAsync(
                new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang"), RuntimeModuleSelection.Managed("lists")]),
                RuntimeNativePrimitives.InternalScalars413,
                CancellationToken.None
            )
            : new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            if (!Term.A("ok").Equals(await image.Invoke(context, "probe")))
            {
                throw new InvalidOperationException(WrongResult);
            }

            return Nil.Value;
        });
    }
}
