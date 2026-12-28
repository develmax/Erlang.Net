using Erlang;
using static Erlang.Term;

string lane=args[0],data=Path.GetFullPath(args[1]),name=args[2];
bool strict=lane switch {"strict"=>true,"beam"=>false,_=>throw new ArgumentException(lane)};
void Check(bool value,string reason)
{
    if (!value) throw new InvalidOperationException(reason);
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
const string module="dirty_context";
var selection=new RuntimeLibrarySelection([strict ? RuntimeModuleSelection.Managed("erlang")
    : RuntimeModuleSelection.BeamWithRegistryImports(module,File.ReadAllBytes(Path.Combine(data,module+".beam")),[])]);
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions { ManagedOnly=strict,DirtyCpuSchedulerCount=1,DirtyIoSchedulerCount=1 },
    CancellationToken.None);
var source=vm.LibrarySelection.Modules.Single();
Check(strict?source is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null}
    :source is {Module:module,Backend:RuntimeModuleBackend.Beam,InputSha256:not null},"caller source");
await vm.InitializeModulesAsync(registry=>RuntimeBootstrapDebugDirty424.Register(vm,registry));
var rows=new List<Term>();
for(int index=0;index<64;index++)
{
    Exception? failure=null;
    var actor=vm.Spawn(async context=>
    {
        async ValueTask<Term> Count()
        {
            var pair=(TupleTerm)await vm.Modules.Call(context,"erlang","statistics",A("context_switches"));
            Equal(pair.Items[1],I(0));
            return pair.Items[0];
        }
        async Task<Term> Observe()
        {
            var values=new List<Term>{await Count()};
            foreach(var (mode,via) in new[]{("normal",true),("dirty_cpu",false),("dirty_io",false),
                                          ("dirty_cpu",true),("dirty_io",true)})
            {
                var kind=via
                    ? await vm.Modules.Call(context,"erts_debug","dirty",A(mode),A("scheduler"),A("type"))
                    : await vm.Modules.Call(context,"erts_debug",mode,A("scheduler"),A("type"));
                Equal(A(mode),kind);
                values.Add(await Count());
            }
            return new TupleTerm(values.ToArray());
        }
        try
        {
            rows.Add(strict?await Observe():await vm.Modules.Call(context,module,"run"));
        }
        catch(Exception ex)
        {
            failure=ex;
            if(ex is ErlangException guest) Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
        }
        return Nil.Value;
    });
    Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(10)));
    if(failure is not null)throw new InvalidOperationException(lane,failure);
}
if(strict)
{
    vm.AssertManagedOnly();
    Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Erlang.Runtime.Beam"),"engine");
}
File.WriteAllBytes(Path.Combine(data,$"{lane}-{name}.etf"),ExternalTermFormat.Encode(Cons.From(rows)));
Console.WriteLine($"ok {lane} samples={rows.Count} first={rows[0]}");
