using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

string phase=args[0], data=Path.GetFullPath(args[1]);
const string module="float_conversion";
byte[] image=File.ReadAllBytes(Path.Combine(data,module+".beam"));
var rows=Cons.Items(ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,"oracle.etf")))).Cast<TupleTerm>().ToArray();
if(rows.Length!=565) throw new InvalidOperationException("oracle length");
await using var vm=await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(
    [RuntimeModuleSelection.BeamWithRegistryImports(module,image,[])]));
var source=vm.LibrarySelection.Modules.Single();
if(source.Backend!=RuntimeModuleBackend.Beam || !string.Equals(source.InputSha256,Convert.ToHexString(SHA256.HashData(image)),StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("BEAM source");
int errors=0, mismatches=0;
var actual=new List<Term>();
Exception? failure=null;
var actor=vm.Spawn(async context=>
{
    try
    {
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];
            string method=((Atom)row.Items[0]).Name;
            Term result;
            try
            {
                var argv=Cons.Items(row.Items[1]).ToArray();
                result=Tuple(A("return"),await vm.Modules.Call(context,module,method,argv));
            }
            catch(ErlangException error)
            {
                errors++;
                result=Tuple(A(error.ExceptionClass),error.Reason,error.StackTraceTerm);
            }
            if(!row.Items[2].Equals(result))
            {
                mismatches++;
                Console.Error.WriteLine($"#{i} {method} {row.Items[1]} expected {row.Items[2]}, got {result}");
            }
            actual.Add(Tuple(row.Items[0],row.Items[1],result));
        }
        File.WriteAllBytes(Path.Combine(data,phase+".etf"),ExternalTermFormat.Encode(Cons.From(actual)));
    }
    catch(Exception ex) { failure=ex; }
    return Nil.Value;
});
var reason=await actor.Completion.WaitAsync(TimeSpan.FromSeconds(60));
if(failure!=null) throw new InvalidOperationException("float conversion",failure);
if(!reason.Equals(A("normal"))||errors!=32||mismatches!=0)
    throw new InvalidOperationException($"exit={reason} errors={errors} mismatches={mismatches}");
Console.WriteLine($"ok {phase} exact={rows.Length} errors={errors}");
