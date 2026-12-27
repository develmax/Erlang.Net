using Erlang;
using static Erlang.Term;

string lane=args[0],data=Path.GetFullPath(args[1]),name=args[2];
bool strict=lane switch {"strict"=>true,"beam"=>false,_=>throw new ArgumentException(lane)};
var reference=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,name+".etf")));
void Check(bool value,string reason)
{
    if(!value)throw new InvalidOperationException(reason);
}
void Equal(Term a,Term b)=>Check(a.Equals(b),$"{a} != {b}");
if(strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name=>name.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)),"embedded resources");
    foreach(string path in new[]{data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(),"BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"engine");
}
const string module="processor_capacity";
var selection=new RuntimeLibrarySelection([strict ? RuntimeModuleSelection.Managed("erlang")
    : RuntimeModuleSelection.BeamWithRegistryImports(module,File.ReadAllBytes(Path.Combine(data,module+".beam")),[])]);
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions { ManagedOnly=strict,DirtyCpuSchedulerCount=1,DirtyIoSchedulerCount=1 },
    CancellationToken.None);
var source=vm.LibrarySelection.Modules.Single();
Check(strict?source is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null}
    :source is {Module:module,Backend:RuntimeModuleBackend.Beam,InputSha256:not null},"source");
Exception? failure=null;
var results=new List<Term>();
var actor=vm.Spawn(async context=>
{
    ValueTask<Term> Query(string key)=>vm.Modules.Call(context,"erlang","system_info",A(key));
    ValueTask<Term> Online(Term number)=>vm.Modules.Call(context,"erlang","system_flag",A("schedulers_online"),number);
    async Task Sample()
    {
        Term tuple=strict ? Tuple(await Query("logical_processors"),await Query("logical_processors_online"),
            await Query("logical_processors_available"),await Query("cpu_quota")) :
            await vm.Modules.Call(context,module,"run");
        results.Add(tuple);
        Equal(reference.Items[1],tuple);
    }
    try
    {
        var n=reference.Items[0];
        Equal(n,await Query("schedulers"));
        await Sample();
        Equal(n,await Online(I(1)));
        await Sample();
        Equal(I(1),await Online(n));
        await Sample();
    }
    catch(Exception ex)
    {
        failure=ex;
        if(ex is ErlangException guest)Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
    }
    return Nil.Value;
});
Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(20)));
File.WriteAllBytes(Path.Combine(data,$"{lane}-{name}.etf"),ExternalTermFormat.Encode(Cons.From(results)));
if(failure is not null)throw new InvalidOperationException(lane,failure);
if(strict)
{
    vm.AssertManagedOnly();
    Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Erlang.Runtime.Beam"),"interpreter");
}
Console.WriteLine($"ok {lane} {name} samples={results.Count} values={results[0]}");
