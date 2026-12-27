using Erlang;
using Erlang.Tests;
using System.Security.Cryptography;
using System.Text.Json;

var route=args[0];
if (!OperatingSystem.IsWindows() || route is not ("Managed" or "Pure"))
    throw new InvalidOperationException("Unexpected route or host");
if (route=="Managed" && !string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),args[1],StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Runtime mismatch");
if (route=="Pure" && (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PATH"))
    || Directory.EnumerateFiles(AppContext.BaseDirectory,"*.beam",SearchOption.AllDirectories).Any()
    || Directory.EnumerateFiles(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll",SearchOption.AllDirectories).Any()
    || typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(name=>name.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal))))
    throw new InvalidOperationException("Unexpected OTP image, engine, pinned resources or executable search path");
await using var vm=await ZlibContract.Create();
var bytes=File.ReadAllBytes("calls.etf");
const string fingerprint="21457B59D4E2F4D0BF9E2534AED5023E5144401A2D7EA23CD5D1939C5A1FE55F";
if(Convert.ToHexString(SHA256.HashData(bytes))!=fingerprint)
    throw new InvalidDataException("Different trace input");
var rows=Cons.Items(ExternalTermFormat.Decode(bytes,bytes.Length)).Cast<TupleTerm>().ToArray();
var groups=new List<List<TupleTerm>>();
foreach(var row in rows)
{
    if(row.Items[0] is Atom {Name:"open"}) groups.Add([]);
    groups[^1].Add(row);
}
if(groups.Count!=1009 || rows.Length!=6947)
    throw new InvalidDataException("Unexpected stream or operation count");
var outputs=new List<Term>();
var counts = new Dictionary<string,int>();
int index=0;
foreach(var group in groups)
{
    await ZlibContract.Exercise(vm,async caller=>{
        Term? stream=null;
        foreach(var step in group)
        {
            var name=((Atom)step.Items[0]).Name;
            var args=Cons.Items(step.Items[1]).Select(arg=>arg is Atom{Name:"$z"}
                ? stream??throw new InvalidDataException("Missing stream") :arg).ToArray();
            var response=await vm.Modules.Call(caller,"zlib",name,args);
            if(name=="open")
            {
                if(response is not ReferenceTerm reference)throw new InvalidDataException("Missing resource");
                stream=reference;
                response=Term.A("$z");
            }
            if(!response.Equals(step.Items[2]))
                throw new InvalidDataException($"Different result in call {index} {name}/{args.Length}");
            outputs.Add(Term.Tuple(step.Items[0],step.Items[1],response));
            string key=name+"/"+args.Length;
            counts[key]=counts.GetValueOrDefault(key)+1;
            index++;
        }
    });
}
var actual=ExternalTermFormat.Encode(Cons.From(outputs));
if(!actual.AsSpan().SequenceEqual(bytes))throw new InvalidDataException("Trace bytes differ");
File.WriteAllBytes("calls-"+route+".etf",actual);
Console.WriteLine($"{route} {outputs.Count} calls {groups.Count} streams {JsonSerializer.Serialize(counts)}");
vm.AssertManagedOnly();
