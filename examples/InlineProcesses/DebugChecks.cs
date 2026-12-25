using System.Reflection.Metadata;
using Erlang;
using Erlang.Compiler;

internal static class DebugChecks
{
    public static async Task Verify(ProcessRuntime runtime)
    {
        int visits = 0;
        var worker = runtime.Spawn(async context =>
        {
            var expression = new Parser("receive {message, Value} ->\n erlang:abs(Value) end").ParseExpression();
            var result = await Execution.EvaluateDebugAsync(
                expression,
                context,
                (line, bindings) =>
            {
                if (line != 2 || !bindings.TryGetValue("Value", out var value) || !value.Equals(Term.I(-7)))
                    throw new InvalidOperationException("Wrong call location or receive binding.");
                visits++;
            }
            );
            if (!result.Equals(Term.I(7)))
                throw new InvalidOperationException(result.ToString());

            return result;
        });
        runtime.Send(worker.Pid, Term.Tuple(Term.A("message"), Term.I(-7)));
        var reason = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        if (!reason.Equals(Term.A(ProcessExitReasons.Normal)) || visits != 1)
            throw new InvalidOperationException($"Debug probe failed with {reason} and {visits} calls.");

#if DEBUG
        using var file = File.OpenRead(Path.ChangeExtension(typeof(DebugChecks).Assembly.Location, ".pdb"));
        using var provider = MetadataReaderProvider.FromPortablePdbStream(file);
        var reader = provider.GetMetadataReader();
        bool mapped = false;
        foreach (var handle in reader.MethodDebugInformation)
        {
            var method = reader.GetMethodDebugInformation(handle);
            foreach (var point in method.GetSequencePoints().Where(point => !point.IsHidden))
            {
                var doc = reader.GetDocument(point.Document.IsNil ? method.Document : point.Document);
                string path = reader.GetString(doc.Name);
                if (Path.GetFileName(path) == "Program.cs" && File.Exists(path) &&
                    File.ReadLines(path).ElementAt(point.StartLine - 1).Contains("io:format", StringComparison.Ordinal))
                    mapped = true;
            }
        }
        if (!mapped)
            throw new InvalidOperationException("Missing source location for io:format.");
#endif
        Console.WriteLine("PASS runtime debug callback and receive bindings");
    }
}
