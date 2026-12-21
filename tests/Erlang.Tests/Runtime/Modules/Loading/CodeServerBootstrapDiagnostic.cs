using System.Text.Json;

namespace Erlang.Tests;

internal static class CodeServerBootstrapDiagnostic
{
    internal static async Task Capture(ProcessRuntime runtime, string output)
    {
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term pids = await actor.InvokeAsync(async context => await runtime.Modules.Call(context,
            CodeServerOriginalNames.Erts, CodeServerBootstrapDiagnosticNames.Processes));
        var rows = new List<object>();
        foreach (Term pid in Cons.Items(pids))
        {
            Term info = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                CodeServerOriginalNames.Erts,
                CodeServerBootstrapDiagnosticNames.ProcessInfo,
                pid,
                Cons.From(CodeServerBootstrapDiagnosticNames.Keys.Select(Term.A))
            ));
            rows.Add(new { Pid = OwnedFunctionOriginalTerms.Typed(pid), Info = OwnedFunctionOriginalTerms.Typed(info) });
        }
        File.WriteAllText(Path.Combine(output, CodeServerBootstrapDiagnosticNames.File), JsonSerializer.Serialize(rows));
    }
}
