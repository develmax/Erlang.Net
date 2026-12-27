using System.Diagnostics;
using Erlang.Differential;

var fixture = CompiledModuleCases.All.Single(c => c.Name == "queue/core/ordering");
using var process = Process.GetCurrentProcess();
foreach (var len in args.Select(int.Parse))
{
    using var artifact = GeneratedModuleCompiler.Compile(fixture.Source.Replace("1024", len.ToString()));
    var started = Stopwatch.GetTimestamp();
    var before = GC.GetTotalAllocatedBytes(true);
    var cpu = process.TotalProcessorTime;
    var result = await CompiledModuleExecution.Run(artifact, fixture.CallerContext);
    var used = process.TotalProcessorTime - cpu;
    var elapsed = Stopwatch.GetElapsedTime(started);
    var after = GC.GetTotalAllocatedBytes(true);
    if (!result.Equals(fixture.Expected)) throw new InvalidOperationException(result.ToString());
    Console.WriteLine($"{len} {elapsed.TotalMilliseconds:F1} {used.TotalMilliseconds:F1} {after - before} {artifact.CSharpSha256}");
}
