using System.Text.Json;

namespace Erlang.Tests;

internal static class CodeServerOriginalChecks
{
    // Root supplies the real configured runtime (original init/loader/libraries and actual file native bodies).
    // This consumer never installs substitute init/loader handlers or imports expected observations into the VM.
    internal static async Task Run(ProcessRuntime runtime, CancellationToken cancellation)
    {
        CodeServerOriginalFixture.Require(runtime.Modules.SourceOwner(CodeServerOriginalNames.Init,
            CodeServerOriginalNames.Boot, 1) is PreparedBeamImage);
        foreach (string worker in new[] { CodeServerOriginalNames.Subject, CodeServerOriginalNames.Observer })
            CodeServerOriginalFixture.Require(!runtime.Modules.IsModuleLoaded(worker));
        string output = Path.GetFullPath(Path.Combine(CodeServerOriginalNames.OutputRoot,
            Guid.NewGuid().ToString(CodeServerOriginalNames.GuidFormat)));
        Directory.CreateDirectory(output);
        BitString[] arguments = CodeServerOriginalFixture.Create(output);
        await using (var fileActor = new RuntimeNodeFoundationHostActor(runtime))
        {
            string bootFile = Path.Combine(output, CodeServerOriginalNames.BootBase + CodeServerOriginalNames.BootExtension);
            Term read = await fileActor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                CodeServerRuntimeNames.PrimFile,
                CodeServerRuntimeNames.ReadFile,
                CodeServerOriginalFixture.Text(bootFile)
            ));
            File.WriteAllText(
                Path.Combine(output, CodeServerRuntimeNames.FileProbe),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(read))
            );
            CodeServerOriginalFixture.Require(read.Equals(Term.Tuple(Term.A(CodeServerRuntimeNames.Ok), new BitString(File.ReadAllBytes(bootFile)))));
            // Diagnostic only: the pinned default prim_state exercises the exported
            // filesystem path before SAFE2 can mask a missing dependency as error.
            Term primitive = await fileActor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                CodeServerOriginalNames.Loader,
                CodeServerRuntimeNames.PrimitiveRead,
                Term.Tuple(
                    Term.A(CodeServerRuntimeNames.PrimitiveState),
                    Term.A(CodeServerRuntimeNames.False),
                    Term.A(CodeServerRuntimeNames.Undefined)
                ),
                CodeServerOriginalFixture.Text(bootFile)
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
        CodeServerOriginalFixture.Require(!session.Completion.IsCompleted);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term actualInit = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            CodeServerOriginalNames.Erts,
            CodeServerOriginalNames.Whereis,
            Term.A(CodeServerOriginalNames.Init)
        ));
        CodeServerOriginalFixture.Require(actualInit.Equals(session.InitializationProcess));
        Term system = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            CodeServerRuntimeNames.ErtsInternal,
            CodeServerRuntimeNames.IsSystemProcess,
            session.InitializationProcess
        ));
        CodeServerOriginalFixture.Require(system.Equals(Term.A(ErlangBooleanAtoms.True)));
        foreach (string worker in new[] { CodeServerOriginalNames.Subject, CodeServerOriginalNames.Observer })
            CodeServerOriginalFixture.Require(runtime.Modules.SourceOwner(worker, CodeServerOriginalNames.ModuleInfo, 0) is PreparedBeamImage);

        async Task<(Term Term, byte[] Bytes)> Capture(string module, string function, string filename)
        {
            Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(context, module, function));
            BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                CodeServerOriginalNames.Erts,
                CodeServerOriginalNames.Encode,
                value
            ));
            File.WriteAllBytes(Path.Combine(output, CodeServerOriginalNames.ActualPrefix + filename), bytes.ToArray());
            File.WriteAllText(
                Path.Combine(output, CodeServerOriginalNames.ActualPrefix + filename + CodeServerOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
            );

            return (value, bytes.ToArray());
        }
        var values = await Capture(CodeServerOriginalNames.Observer, CodeServerOriginalNames.Run, CodeServerOriginalNames.ValuesFile);
        var stacks = await Capture(CodeServerOriginalNames.Observer, CodeServerOriginalNames.Stacks, CodeServerOriginalNames.StacksFile);
        var shutdown = await Capture(CodeServerOriginalNames.Subject, CodeServerOriginalNames.Shutdown, CodeServerOriginalNames.ShutdownFile);
        // All real guest routes and encoders have settled before passive original decode.
        var differences = new List<object>();
        int examined = 0, equal = 0;
        foreach (var pair in new[] { (Actual: values, Name: CodeServerOriginalNames.ValuesFile),
            (Actual: stacks, Name: CodeServerOriginalNames.StacksFile), (Actual: shutdown, Name: CodeServerOriginalNames.ShutdownFile) })
        {
            byte[] bytes = CodeServerOriginalFixture.Resource(pair.Name);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, CodeServerOriginalNames.ExpectedPrefix + pair.Name), bytes);
            File.WriteAllText(
                Path.Combine(output, CodeServerOriginalNames.ExpectedPrefix + pair.Name + CodeServerOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            if (pair.Name == CodeServerOriginalNames.ValuesFile)
                equal += IoPrintableOriginalComparison.Rows(
                    expected,
                    pair.Actual.Term,
                    pair.Name,
                    CodeServerOriginalNames.Rows,
                    differences,
                    ref examined
                );
            else if (pair.Name == CodeServerOriginalNames.StacksFile)
                equal += IoPrintableOriginalComparison.Profiles(
                    expected,
                    pair.Actual.Term,
                    CodeServerOriginalNames.Rows,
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
            Path.Combine(output, CodeServerOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                ExpectedRows = CodeServerOriginalNames.WholeRows,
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
        CodeServerOriginalFixture.Require(examined == CodeServerOriginalNames.WholeRows && equal == examined && differences.Count == 0);
    }
}
