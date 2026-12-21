using System.Text;

namespace Erlang.Tests;

internal static class CodeServerBootstrapLifecycleChecks
{
    internal static async Task Run()
    {
        await using (var unconfigured = new ProcessRuntime())
        {
            bool refused = false;
            try
            {
                _ = await unconfigured.StartOtpBootAsync([]);
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }
            Require(refused && unconfigured.WhereIs(CodeServerOriginalNames.Init).Equals(unconfigured.InitializationPid));
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            bool observed = false;
            try
            {
                _ = await unconfigured.StartOtpBootAsync([], canceled.Token);
            }
            catch (OperationCanceledException)
            {
                observed = true;
            }
            Require(observed && unconfigured.IsAlive(unconfigured.InitializationPid)
                && unconfigured.WhereIs(CodeServerOriginalNames.Init).Equals(unconfigured.InitializationPid));
        }
        await using ProcessRuntime runtime = await CodeServerRuntimeChecks.Create();
        string output = Path.GetFullPath(Path.Combine(CodeServerOriginalNames.OutputRoot,
            Guid.NewGuid().ToString(CodeServerOriginalNames.GuidFormat)));
        Directory.CreateDirectory(output);
        BitString[] arguments = CodeServerOriginalFixture.Create(output);
        Term id = Term.Tuple(
            CodeServerOriginalFixture.Text(CodeServerBootstrapLifecycleNames.CancelledBoot),
            CodeServerOriginalFixture.Text(CodeServerOriginalNames.Version)
        );
        Term script = Term.Tuple(
            Term.A(CodeServerOriginalNames.Script),
            id,
            Term.List(
            Term.Tuple(
                Term.A(CodeServerOriginalNames.Apply),
                Term.Tuple(Term.A(CodeServerOriginalNames.Init),
                Term.A(CodeServerBootstrapLifecycleNames.WaitUntilStarted), Nil.Value)
            ))
        );
        File.WriteAllBytes(
            Path.Combine(output, CodeServerOriginalNames.BootBase + CodeServerOriginalNames.BootExtension),
            ExternalTermFormat.Encode(script)
        );
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        Task<RuntimeOtpBootSession> startup = runtime.StartOtpBootAsync(arguments, cancellation.Token);
        DateTime deadline = DateTime.UtcNow.AddSeconds(4);
        while (runtime.WhereIs(CodeServerOriginalNames.Init) is not Pid selected || selected.Equals(runtime.InitializationPid))
        {
            Require(DateTime.UtcNow < deadline && !startup.IsCompleted);
            await Task.Delay(1);
        }
        Term processes;
        await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
        {
            while (true)
            {
                Term actual = await actor.InvokeAsync(async context => await runtime.Modules.Call(context,
                    CodeServerOriginalNames.Init, CodeServerBootstrapLifecycleNames.ScriptId));
                if (actual.Equals(id)) break;
                Require(DateTime.UtcNow < deadline && !startup.IsCompleted);
            }
            processes = await actor.InvokeAsync(async context => await runtime.Modules.Call(context,
                CodeServerOriginalNames.Erts, CodeServerBootstrapDiagnosticNames.Processes));
        }
        Require(!startup.IsCompleted);
        cancellation.Cancel();
        bool stopped = false;
        try
        {
            _ = await startup;
        }
        catch (OperationCanceledException)
        {
            stopped = true;
        }
        Require(stopped && Cons.Items(processes).Cast<Pid>().All(pid => !runtime.IsAlive(pid)));
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(CodeServerBootstrapLifecycleNames.Missing);
    }
}
