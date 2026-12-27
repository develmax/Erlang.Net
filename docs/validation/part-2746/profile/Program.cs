using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Globalization;
CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
var root=Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving+= (c,n)=>File.Exists(Path.Combine(root,n.Name+".dll")) ? c.LoadFromAssemblyPath(Path.Combine(root,n.Name+".dll")) : null;
var a=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(root,"Erlang.Tests.dll"));
byte[] Bytes(string suffix)
{
    using var s=a.GetManifestResourceStream(a.GetManifestResourceNames().Single(n=>n.EndsWith(suffix,StringComparison.Ordinal)))!;
    using var b=new MemoryStream();
    s.CopyTo(b);
    return b.ToArray();
}
var entry=a.GetType("Erlang.Tests.DigraphContract", true)!.GetMethod("Replay",BindingFlags.Static|BindingFlags.NonPublic)!;
var graph=Bytes("Erlang.Tests.Graph.digraph.beam");
var utilities=Bytes("Erlang.Tests.Graph.digraph_utils.beam");
var fixture=Bytes("digraph_contract.etf");
var expected=SHA256.HashData(fixture);
using var p=Process.GetCurrentProcess();
Console.WriteLine($"cpus {Environment.ProcessorCount} input {Convert.ToHexString(expected)}");
foreach(var m in args.Skip(1))
{
    var parameters=new object?[] {fixture, m is "Beam" or "BeamGraph" ? graph : null, m is "Beam" or "BeamUtils" ? utilities : null};
    var allocated=GC.GetTotalAllocatedBytes(true);
    var before=p.TotalProcessorTime;
    var start=Stopwatch.GetTimestamp();
    var capture=await (Task<byte[]>)entry.Invoke(null,parameters)!;
    var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    var cpu=(p.TotalProcessorTime-before).TotalMilliseconds;
    var bytes=GC.GetTotalAllocatedBytes(true)-allocated;
    if (!SHA256.HashData(capture).AsSpan().SequenceEqual(expected)) throw new Exception("changed fixture");
    Console.WriteLine($"{DateTime.UtcNow:o} {m} {elapsed:F1} {cpu:F1} {bytes} {p.PeakWorkingSet64}");
}
foreach (var asm in AppDomain.CurrentDomain.GetAssemblies().Where(n=>n.GetName().Name?.StartsWith("Erlang.") is true))
{
    if (!string.Equals(Path.GetDirectoryName(asm.Location),root,StringComparison.OrdinalIgnoreCase)) throw new Exception(asm.Location);
    Console.WriteLine($"{asm.GetName().Name} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(asm.Location)))}");
}
