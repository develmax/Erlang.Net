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
var bytes=File.ReadAllBytes("matrix.etf");
var groups=(TupleTerm)ExternalTermFormat.Decode(bytes);
var inputs=Cons.Items(groups.Items[0]).Cast<BitString>().ToArray();
var rows=Cons.Items(groups.Items[1]).Cast<TupleTerm>().ToArray();
if(inputs.Length!=38 || rows.Length!=642)throw new InvalidDataException($"rows={rows.Length} inputs={inputs.Length}");
var issues=new List<object>();
using var digests=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
static IEnumerable<BitString> Segments(Term list)
{
    if (list is BitString segment)
    {
        yield return segment;
        yield break;
    }
    foreach(var element in Cons.Items(list))
    foreach(var part in Segments(element))yield return part;
}
static byte[] Merge(Term list) =>Segments(list).SelectMany(bytes=>bytes.ToArray()).ToArray();
static int[] Splits(Term list) =>Segments(list).Select(bytes=>bytes.ToArray().Length).ToArray();
static int Diff(byte[] a,byte[] b)
{
    for(int i=0;i<Math.Min(a.Length,b.Length);i++)if(a[i]!=b[i])return i;
    return a.Length==b.Length?-1:Math.Min(a.Length,b.Length);
}
foreach(var row in rows)
{
    var id=(int)((Integer)row.Items[0]).Value;
    var header=((TupleTerm)row.Items[1]).Items;
    int Field(int i)=>(int)((Integer)header[i]).Value;
    var input=inputs[Field(0)-1];
    int width=Field(2);
    var oracle=File.ReadAllBytes(id+".etf");
    var expected=ExternalTermFormat.Decode(oracle);
    digests.AppendData(oracle);
    string operation="open";
    try
    {
        await ZlibContract.Exercise(vm,async caller=>{
            var stream=await vm.Modules.Call(caller,"zlib","open");
            async Task<Term> Call(string fn,params Term[] extra)
            {
                operation=fn;
                return await vm.Modules.Call(caller,"zlib",fn,[stream,..extra]);
            }
            async Task Ok(string fn,params Term[] extra)
            {
                if(await Call(fn,extra) is not Atom{Name:"ok"})throw new InvalidDataException(fn);
            }
            await Ok("deflateInit",header[1],Term.A("deflated"),header[2],header[3],header[4]);
            var encoded=await Call("deflate",input,Term.A("finish"));
            await Ok("deflateEnd");
            var bytes=ExternalTermFormat.Encode(encoded);
            if(!oracle.AsSpan().SequenceEqual(bytes))
            {
                File.WriteAllBytes($"actual-{id}.etf",bytes);
                var diff=Diff(Merge(expected),Merge(encoded));
                issues.Add(new{id,settings=row.Items[1].ToString(),operation="encode",diff,expected=Splits(expected),actual=Splits(encoded)});
            }
            await Ok("inflateInit",Term.I(width==8?9:width));
            var restored=await Call("inflate",expected);
            await Ok("inflateEnd");
            await Ok("close");
            int delta=Diff(input.ToArray(),Merge(restored));
            if(delta>=0)issues.Add(new{id,settings=row.Items[1].ToString(),operation="decode",delta});
        });
    }
    catch(Exception error)
    {
        issues.Add(new{id,settings=row.Items[1].ToString(),operation,error=error.ToString()});
    }
}
Console.WriteLine($"{route} {inputs.Length} inputs {rows.Length} cases sha256={Convert.ToHexString(digests.GetHashAndReset())} issues={issues.Count}");
File.WriteAllText($"matrix-{route}.json",JsonSerializer.Serialize(issues));
vm.AssertManagedOnly();
if(issues.Count!=0)throw new InvalidDataException("Matrix differences");
