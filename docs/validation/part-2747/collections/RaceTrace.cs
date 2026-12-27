using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Text.Json;
using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;


if (args.Length<2) throw new ArgumentException("Expected operation and fresh result directory");
var folder=Path.GetFullPath(args[1]);
var input=Path.Combine(folder,"own.nettrace");
if (args[0] == "collect")
{
    if (args.Length < 5 || Path.GetFileName(args[2]) != "dotnet.exe" ||
        Path.GetFileName(args[3]) != "exec" || Directory.EnumerateFileSystemEntries(folder).Any())
        throw new InvalidOperationException("Expected a fresh folder and dotnet exec arguments");
    var root = Path.GetDirectoryName(folder)!;
    var start = new ProcessStartInfo(Path.GetFullPath(args[2]))
    {
        WorkingDirectory = Environment.CurrentDirectory, UseShellExecute = false,
        CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
    };
    foreach (var argument in args.Skip(3)) start.ArgumentList.Add(argument);
    var timer = Stopwatch.StartNew();
    using var child = Process.Start(start) ?? throw new InvalidOperationException("Failed to create replay");
    await using var output = File.Create(Path.Combine(root, "stdout.log"));
    await using var error = File.Create(Path.Combine(root, "stderr.log"));
    var stdout = child.StandardOutput.BaseStream.CopyToAsync(output);
    var stderr = child.StandardError.BaseStream.CopyToAsync(error);
    var childExit = child.WaitForExitAsync();


    async Task Observe()
    {

        if (await Task.WhenAny(childExit, Task.Delay(150)) == childExit)
            throw new InvalidOperationException("The replay finished before sampling");
        var client = new DiagnosticsClient(child.Id);
        var events = new[] {
            new EventPipeProvider("Microsoft-Windows-DotNETRuntime",EventLevel.Verbose,(long)ClrTraceEventParser.Keywords.GC),
            new EventPipeProvider("Microsoft-DotNETCore-SampleProfiler",EventLevel.Informational)
        };
        using var session = client.StartEventPipeSession(events, true, 64);
        await using var dest = File.Create(input);
        var pump = session.EventStream.CopyToAsync(dest);
        var startMs = timer.Elapsed.TotalMilliseconds;
        await Task.WhenAny(childExit, Task.Delay(24500));
        var stopMs = timer.Elapsed.TotalMilliseconds;
        if (!child.HasExited) session.Stop();
        await pump.WaitAsync(TimeSpan.FromSeconds(20));
        var endMs = timer.Elapsed.TotalMilliseconds;
        File.WriteAllText(Path.Combine(folder,"interval.json"),
            JsonSerializer.Serialize(new { startMs, stopMs, endMs, bytes = dest.Length }));
    }
    Task observation = Observe();
    await childExit;
    await Task.WhenAll(stdout,stderr);
    File.WriteAllText(Path.Combine(folder,"process.json"),
        JsonSerializer.Serialize(new { elapsedMs=timer.Elapsed.TotalMilliseconds,cpuMs=child.TotalProcessorTime.TotalMilliseconds,child.ExitCode }));
    await observation;
}
else if (args[0] != "read") throw new ArgumentException("Unknown mode");
var startLog=TraceLog.CreateFromEventPipeDataFile(input);
using var log=new TraceLog(startLog);

var rows=new Dictionary<string,Summary>();
const string current="race";
int samples=0,allocations=0;
foreach(TraceEvent evt in log.Events)
{
    bool tick=evt is GCAllocationTickTraceData;
    bool sample=evt.ProviderName=="Microsoft-DotNETCore-SampleProfiler";
    if(!tick&&!sample)continue;
    if(!rows.TryGetValue(current,out var details))rows[current]=details=new Summary();
    var frames=new List<string>();
    for(var frame=evt.CallStack();frame is not null && frames.Count<14;frame=frame.Caller)
    {
        string name=frame.CodeAddress.FullMethodName??"";
        if(name.StartsWith("Erlang.",StringComparison.Ordinal))frames.Add(name.Split('(')[0]);
    }
    string first=frames.Count>0 ? frames[0] : "No resolved Erlang frame";
    if(evt is GCAllocationTickTraceData allocation)
    {
        ++allocations;
        long bytes=allocation.AllocationAmount64;
        details.Allocated+=bytes;
        details.Add(details.Types,allocation.TypeName??"Unknown",bytes);
        details.Add(details.AllocationLeaves,first,bytes);
        details.Add(details.AllocationChains,string.Join(" > ",frames.Take(10)),bytes);
    }
    else
    {
        ++samples;
        details.Samples++;
        details.Add(details.CpuLeaves,first,1);
        details.Add(details.CpuChains,string.Join(" > ",frames.Take(10)),1);
    }
}
var data=new {samples,allocations,lost=log.EventsLost,
    groups=rows.ToDictionary(k=>k.Key,k=>k.Value.Report())};
File.WriteAllText(Path.Combine(folder,"summary.json"),JsonSerializer.Serialize(data,new JsonSerializerOptions {WriteIndented=true}));
Console.WriteLine($"Diagnostic samples {samples}, allocations {allocations}, lost {log.EventsLost}");
if(samples==0||allocations==0||log.EventsLost!=0)
    throw new InvalidDataException("Incomplete event data");

internal class Summary
{
    public long Allocated, Samples;
    public Dictionary<string,long> Types=new(), AllocationLeaves=new(), AllocationChains=new(), CpuLeaves=new(), CpuChains=new();
    public void Add(Dictionary<string,long> dest,string name,long increment) => dest[name]=dest.GetValueOrDefault(name)+increment;
    private static Dictionary<string,long> Top(Dictionary<string,long> source) =>
        source.OrderByDescending(pair=>pair.Value).Take(25).ToDictionary(k=>k.Key,k=>k.Value);
    public object Report() => new {Allocated, Samples, Types=Top(Types), AllocationLeaves=Top(AllocationLeaves),
        AllocationChains=Top(AllocationChains), CpuLeaves=Top(CpuLeaves), CpuChains=Top(CpuChains)};
}
