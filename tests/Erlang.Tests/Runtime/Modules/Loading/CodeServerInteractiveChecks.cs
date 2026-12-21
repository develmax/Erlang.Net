using System.Text.Json;

namespace Erlang.Tests;

internal static class CodeServerInteractiveChecks
{
    internal static Task Empty() => Compare(false);

    internal static Task App() => Compare(true);

    private static async Task Compare(bool app)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using ProcessRuntime runtime = await CodeServerRuntimeChecks.Create(
            [CodeServerInteractiveNames.Subject, CodeServerInteractiveNames.Observer]
        );
        await using (var environmentActor = new RuntimeNodeFoundationHostActor(runtime))
        {
            await environmentActor.InvokeAsync(async context =>
            {
                _ = await runtime.Modules.Call(
                    context,
                    CodeServerInteractiveNames.Os,
                    CodeServerInteractiveNames.UnsetEnv,
                    CodeServerInteractiveFixture.Text(CodeServerInteractiveNames.ErlLibs)
                );
                Term value = await runtime.Modules.Call(
                    context,
                    CodeServerInteractiveNames.Os,
                    CodeServerInteractiveNames.GetEnv,
                    CodeServerInteractiveFixture.Text(CodeServerInteractiveNames.ErlLibs)
                );
                CodeServerInteractiveFixture.Require(value.Equals(Term.A(ErlangBooleanAtoms.False)));

                return true;
            });
        }
        await Run(runtime, app, cancellation.Token);
    }

    // Root supplies the real configured runtime (original init/loader/libraries and actual file native bodies).
    // This consumer never installs substitute init/loader handlers or imports expected observations into the VM.
    internal static async Task Run(ProcessRuntime runtime, bool app, CancellationToken cancellation)
    {
        CodeServerInteractiveFixture.Require(runtime.Modules.SourceOwner(CodeServerInteractiveNames.Init,
            CodeServerInteractiveNames.Boot, 1) is PreparedBeamImage);
        foreach (string worker in new[] { CodeServerInteractiveNames.Subject, CodeServerInteractiveNames.Observer })
            CodeServerInteractiveFixture.Require(!runtime.Modules.IsModuleLoaded(worker));
        string output = Path.GetFullPath(Path.Combine(
            CodeServerInteractiveNames.OutputRoot,
            app ? CodeServerInteractiveNames.App : CodeServerInteractiveNames.Empty,
            Guid.NewGuid().ToString(CodeServerInteractiveNames.GuidFormat)
        ));
        Directory.CreateDirectory(output);
        BitString[] arguments = CodeServerInteractiveFixture.Create(output, app);
        await using (var fileActor = new RuntimeNodeFoundationHostActor(runtime))
        {
            string bootFile = Path.Combine(output, CodeServerInteractiveNames.BootBase + CodeServerInteractiveNames.BootExtension);
            Term read = await fileActor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                CodeServerRuntimeNames.PrimFile,
                CodeServerRuntimeNames.ReadFile,
                CodeServerInteractiveFixture.Text(bootFile)
            ));
            File.WriteAllText(
                Path.Combine(output, CodeServerRuntimeNames.FileProbe),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(read))
            );
            CodeServerInteractiveFixture.Require(read.Equals(Term.Tuple(Term.A(CodeServerRuntimeNames.Ok), new BitString(File.ReadAllBytes(bootFile)))));
            // Diagnostic only: the pinned default prim_state exercises the exported
            // filesystem path before SAFE2 can mask a missing dependency as error.
            Term primitive = await fileActor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                CodeServerInteractiveNames.Loader,
                CodeServerRuntimeNames.PrimitiveRead,
                Term.Tuple(
                    Term.A(CodeServerRuntimeNames.PrimitiveState),
                    Term.A(CodeServerRuntimeNames.False),
                    Term.A(CodeServerRuntimeNames.Undefined)
                ),
                CodeServerInteractiveFixture.Text(bootFile)
            ));
            File.WriteAllText(
                Path.Combine(output, CodeServerRuntimeNames.LoaderProbe),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(primitive))
            );
        }
        Task<RuntimeOtpBootSession> startup = runtime.StartOtpBootAsync(arguments, cancellation);
        if (await Task.WhenAny(startup, Task.Delay(TimeSpan.FromSeconds(1), cancellation)) != startup)
            await CodeServerBootstrapDiagnostic.Capture(runtime, output);
        RuntimeOtpBootSession session = await startup;
        CodeServerInteractiveFixture.Require(!session.Completion.IsCompleted);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term actualInit = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            CodeServerInteractiveNames.Erts,
            CodeServerInteractiveNames.Whereis,
            Term.A(CodeServerInteractiveNames.Init)
        ));
        CodeServerInteractiveFixture.Require(actualInit.Equals(session.InitializationProcess));
        Term system = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            CodeServerRuntimeNames.ErtsInternal,
            CodeServerRuntimeNames.IsSystemProcess,
            session.InitializationProcess
        ));
        CodeServerInteractiveFixture.Require(system.Equals(Term.A(ErlangBooleanAtoms.True)));
        foreach (string worker in new[] { CodeServerInteractiveNames.Subject, CodeServerInteractiveNames.Observer })
            CodeServerInteractiveFixture.Require(runtime.Modules.SourceOwner(worker, CodeServerInteractiveNames.ModuleInfo, 0) is PreparedBeamImage);

        async Task<(Term Term, byte[] Bytes)> Capture(string module, string function, string filename)
        {
            Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(context, module, function));
            BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                CodeServerInteractiveNames.Erts,
                CodeServerInteractiveNames.Encode,
                value
            ));
            File.WriteAllBytes(Path.Combine(output, CodeServerInteractiveNames.ActualPrefix + filename), bytes.ToArray());
            File.WriteAllText(
                Path.Combine(output, CodeServerInteractiveNames.ActualPrefix + filename + CodeServerInteractiveNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
            );

            return (value, bytes.ToArray());
        }
        var values = await Capture(CodeServerInteractiveNames.Observer, CodeServerInteractiveNames.Run, CodeServerInteractiveNames.ValuesFile);
        var stacks = await Capture(CodeServerInteractiveNames.Observer, CodeServerInteractiveNames.Stacks, CodeServerInteractiveNames.StacksFile);
        var shutdown = await Capture(
            CodeServerInteractiveNames.Subject,
            CodeServerInteractiveNames.Shutdown,
            CodeServerInteractiveNames.ShutdownFile
        );
        // All real guest routes and encoders have settled before passive original decode.
        var differences = new List<object>();
        int examined = 0, equal = 0;
        foreach (var pair in new[] { (Actual: values, Name: CodeServerInteractiveNames.ValuesFile),
            (Actual: stacks, Name: CodeServerInteractiveNames.StacksFile), (Actual: shutdown, Name: CodeServerInteractiveNames.ShutdownFile) })
        {
            byte[] bytes = CodeServerInteractiveFixture.Resource((app ? CodeServerInteractiveNames.App : CodeServerInteractiveNames.Empty)
                + CodeServerInteractiveNames.Separator + pair.Name);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, CodeServerInteractiveNames.ExpectedPrefix + pair.Name), bytes);
            File.WriteAllText(
                Path.Combine(output, CodeServerInteractiveNames.ExpectedPrefix + pair.Name + CodeServerInteractiveNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            if (pair.Name == CodeServerInteractiveNames.ValuesFile)
                equal += IoPrintableOriginalComparison.Rows(
                    expected,
                    pair.Actual.Term,
                    pair.Name,
                    CodeServerInteractiveNames.Rows,
                    differences,
                    ref examined
                );
            else if (pair.Name == CodeServerInteractiveNames.StacksFile)
                equal += IoPrintableOriginalComparison.Profiles(
                    expected,
                    pair.Actual.Term,
                    CodeServerInteractiveNames.Rows,
                    differences,
                    ref examined
                );
            else
            {
                examined++;
                if (expected.Equals(pair.Actual.Term)) equal++;
            }
            if (!expected.Equals(pair.Actual.Term) || !bytes.AsSpan().SequenceEqual(pair.Actual.Bytes))
                differences.Add(new { File = pair.Name, TypedEqual = expected.Equals(pair.Actual.Term), RawEqual = bytes.AsSpan().SequenceEqual(pair.Actual.Bytes) });
        }
        File.WriteAllText(
            Path.Combine(output, CodeServerInteractiveNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Cohort = app ? CodeServerInteractiveNames.App : CodeServerInteractiveNames.Empty,
                ExpectedRows = CodeServerInteractiveNames.WholeRows,
                Examined = examined,
                Equal = equal,
                Differences = differences,
                SessionInitializationMatchesActualRegisteredPid = actualInit.Equals(session.InitializationProcess),
                OriginalNativeProviders = runtime.NativePrimitives,
                ExpectedDecodedAfterAllActualRoutes = true,
                StockCodeServerReplaced = false,
                FakeServiceReplies = false,
                FrameProjection = false
            })
        );
        CodeServerInteractiveFixture.Require(examined == CodeServerInteractiveNames.WholeRows && equal == examined && differences.Count == 0);
    }
}
