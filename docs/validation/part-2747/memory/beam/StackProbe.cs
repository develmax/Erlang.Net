using Erlang;
using System.Runtime.ExceptionServices;

internal static class StackProbe
{
    internal static async Task Run(string directory)
    {
        await using var runtime = new ProcessRuntime(2);
        using var prepared = runtime.Modules.PrepareBeam(File.ReadAllBytes(Path.Combine(directory,"stack_case.beam")),
            new BeamDependencySelection(["erlang"]));
        if (runtime.Modules.PublishPreparedBeam(prepared).Status != BeamPublicationStatus.Published)
            throw new InvalidOperationException("stack_case");
        var cases = runtime.ImportExternalTerm(File.ReadAllBytes(Path.Combine(directory, "cases.etf"))).Term;
        int number = 0;
        foreach (Term key in Cons.Items(cases))
        {
            number++;
            Console.WriteLine("start "+key);
            byte[]? result = null;
            Exception? failure = null;
            var process = runtime.Spawn(async context =>
            {
                try
                {
                    Term value = await runtime.Modules.Call(context, "stack_case", "sample", key);
                    if (number == 8)
                        Console.WriteLine("indices " + AtomNameRegistry.IndexOf("key") + "," + AtomNameRegistry.IndexOf("$process_label"));
                    var bytes = (BitString)await runtime.Modules.Call(context, "erlang", "term_to_binary", value);
                    result = bytes.ToArray();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                return Term.A("ok");
            });
            await process.Completion.WaitAsync(TimeSpan.FromSeconds(35));
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
            File.WriteAllBytes(Path.Combine(directory, $"clr-{number}.etf"),result ?? throw new InvalidOperationException("missing result"));
        }
        if (number != 12) throw new InvalidOperationException("Incomplete stack cases");
    }
}
