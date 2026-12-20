using Microsoft.Diagnostics.Tracing.Etlx;
using System.Text.Json;

using var log = new TraceLog(TraceLog.CreateFromEventPipeDataFile(args[0]));
var counts = new Dictionary<string, int>();
foreach (var e in log.Events)
{
    if (e.ProviderName != "Microsoft-DotNETCore-SampleProfiler")
    {
        continue;
    }

    var frames = new List<string>();
    for (var frame = e.CallStack(); frame != null; frame = frame.Caller)
    {
        var method = frame.CodeAddress.FullMethodName;
        if (!string.IsNullOrEmpty(method))
        {
            frames.Add(method.Split('(')[0]);
        }
    }

    if (frames.Any(s => s.StartsWith("Erlang.ModuleRegistry.") && s.Contains("Call")))
    {
        var leaf = frames.FirstOrDefault(s => s.StartsWith("Erlang.")) ?? "unknown";
        counts[leaf] = counts.GetValueOrDefault(leaf) + 1;
    }
}

Console.WriteLine(counts.Values.Sum());
File.WriteAllText(
    args[1],
    JsonSerializer.Serialize(counts.OrderByDescending(p => p.Value).ToDictionary(), new JsonSerializerOptions { WriteIndented = true })
);
