using System.Diagnostics;
using System.Security.Cryptography;
using Erlang;

var release=args[0];
if (!OperatingSystem.IsWindows() || !string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),
        release,StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Unexpected runtime");
const string suite="zlib_SUITE";
var image=File.ReadAllBytes(suite+".beam");
var hash=Convert.ToHexString(SHA256.HashData(image));
if (hash!="92B680880B8665B768DC6ECF853CB02F7453703FBF2F082E31992535A3FBE5AB")
    throw new InvalidDataException("Unexpected suite");
var modules=new RuntimeLibrarySelection([
    RuntimeModuleSelection.Managed("erlang"),RuntimeModuleSelection.Managed("lists"),
    RuntimeModuleSelection.Managed("zlib",["erlang"]),
    RuntimeModuleSelection.BeamWithRegistryImports(suite,image,["erlang","lists","zlib"])
]);
await using var vm=await ProcessRuntime.CreateAsync(modules);
foreach (var choice in vm.LibrarySelection.Modules)
{
    if (choice.Module==suite)
    {
        if (choice.InputSha256!=hash || choice.Backend!=RuntimeModuleBackend.Beam)
            throw new InvalidDataException("Different suite selected");
        Console.WriteLine($"image {suite} {choice.InputSha256} {string.Join(',',choice.RegistryImports)}");
    }
    else if (choice.Backend!=RuntimeModuleBackend.Managed||choice.InputSha256!=null||choice.RegistryImports.Count!=0)
       throw new InvalidDataException("Unexpected dependency "+choice.Module);
}
var fixture=File.ReadAllBytes("suite.etf");
var cases=Cons.Items(ExternalTermFormat.Decode(fixture)).Cast<TupleTerm>().ToArray();
if(cases.Length!=25) throw new InvalidDataException("Suite callback count");
var selected=args.Skip(1).ToHashSet();
var rows=new List<Term>();
var issues=new List<string>();
foreach(var row in cases)
{
    var name=((Atom)row.Items[0]).Name;
    if(selected.Count!=0&&!selected.Contains(name))continue;
    Exception? issue=null;
    Term result=Nil.Value;
    Console.WriteLine($"start {name}");
    var timer=Stopwatch.StartNew();
    var actor=vm.Spawn(async context=>{
        try{ result=await vm.Modules.Call(context,suite,name,Nil.Value); }
        catch(Exception error){issue=error;}
        return Nil.Value;
    });
    var reason=await actor.Completion.WaitAsync(TimeSpan.FromMinutes(1));
    if(issue!=null||reason is not Atom {Name:"normal"}||!row.Items[1].Equals(result))
    {
        Console.WriteLine($"failure {name} {timer.ElapsedMilliseconds} {reason} {issue}");
        issues.Add(name);
        continue;
    }
    rows.Add(Term.Tuple(row.Items[0],result));
    Console.WriteLine($"ok {name} {timer.ElapsedMilliseconds}");
    File.WriteAllBytes("managed-suite.etf",ExternalTermFormat.Encode(Cons.From(rows)));
}
if (issues.Count!=0) throw new InvalidDataException(string.Join(",",issues));
if(selected.Count==0)
{
    var bytes=File.ReadAllBytes("managed-suite.etf");
    if(!bytes.AsSpan().SequenceEqual(fixture)) throw new InvalidDataException("Different suite output");
    Console.WriteLine($"Managed {rows.Count} {bytes.Length} {Convert.ToHexString(SHA256.HashData(bytes))}");
}
else
{
    if(rows.Count!=selected.Count) throw new InvalidDataException("Missing callbacks");
    var expected=Cons.From(cases.Where(row=>selected.Contains(((Atom)row.Items[0]).Name)));
    var bytes=File.ReadAllBytes("managed-suite.etf");
    if(!bytes.AsSpan().SequenceEqual(ExternalTermFormat.Encode(expected)))
        throw new InvalidDataException("Different suite output");
    Console.WriteLine($"Managed {rows.Count} {bytes.Length} {Convert.ToHexString(SHA256.HashData(bytes))}");
}
