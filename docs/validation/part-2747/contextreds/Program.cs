using Erlang;
using static Erlang.Term;

string lane=args[0], data=Path.GetFullPath(args[1]), name=args[2];
bool strict=lane switch { "strict"=>true, "beam" or "entry"=>false, _=>throw new ArgumentException(lane) };
var reference=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,name+".etf")));
void Check(bool condition,string text)
{
    if (!condition) throw new InvalidOperationException($"{lane}: {text}");
}
void Equal(Term expected,Term actual) => Check(expected.Equals(actual), $"expected {expected}, got {actual}");
const string module="context_reductions";
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name=>name.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] {data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(),"BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"engine");
}
var selection=new RuntimeLibrarySelection([strict ? RuntimeModuleSelection.Managed("erlang")
    : RuntimeModuleSelection.BeamWithRegistryImports(module,File.ReadAllBytes(Path.Combine(data,module+".beam")),[])]);
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions(bootstrapFileSystem:true) {
        ManagedOnly=strict,DirtyCpuSchedulerCount=1,DirtyIoSchedulerCount=1
    },CancellationToken.None);
var source=vm.LibrarySelection.Modules.Single();
Check(strict ? source is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null}
    : source is {Module:module,Backend:RuntimeModuleBackend.Beam,InputSha256:not null},"source");
var observations=new List<Term>();
var errors=new List<Term>();
foreach(var row in Cons.Items(reference.Items[0]).Cast<TupleTerm>())
{
    string mode=((Atom)row.Items[0]).Name;
    Term arg=row.Items[1];
    Exception? failure=null;
    var actor=vm.Spawn(async context =>
    {
        ValueTask<Term> Bif(string fn,params Term[] values) => vm.Modules.Call(context,"erlang",fn,values);
        async ValueTask<Term> Count()
        {
            var result=(TupleTerm)await Bif("process_info",context.Self,A("reductions"));
            Equal(A("reductions"),result.Items[0]);
            return result.Items[1];
        }
        async ValueTask<Term> Flag(Term value) => await Bif("process_flag",A("sensitive"),value);
        async ValueTask<Term> Measure()
        {
            var p0=await Count();
            if(mode=="direct")
            {
                Equal(A("false"),await Flag(arg));
                var middle=await Count();
                Equal(arg,await Flag(A("false")));
                return Tuple(p0,middle,await Count());
            }
            Equal(A("true"),await Bif("bump_reductions",arg));
            var p1=await Count();
            Equal(A("false"),await Flag(A("true")));
            var p2=await Count();
            Equal(A("true"),await Flag(A("true")));
            var p3=await Count();
            Equal(A("true"),await Flag(A("false")));
            var p4=await Count();
            Equal(A("true"),await Bif("bump_reductions",I(4000)));
            var p5=await Count();
            Equal(A("true"),await Bif("bump_reductions",I(4001)));
            return Tuple(p0,p1,p2,p3,p4,p5,await Count());
        }
        try
        {
            var result=lane switch
            {
                "strict"=>await Measure(),
                "entry"=>await vm.Modules.Call(context,module,mode,arg),
                _=>await vm.Modules.Call(context,module,"row",A(mode),arg)
            };
            observations.Add(Tuple(A(mode),arg,result));
            Console.WriteLine($"{mode} {arg} => {result}");
        }
        catch(Exception ex) { failure=ex; }
        return Nil.Value;
    });
    Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(15)));
    if(failure is not null) throw new InvalidOperationException(lane,failure);
}
foreach(var row in Cons.Items(reference.Items[1]).Cast<TupleTerm>())
{
    string mod=((Atom)row.Items[0]).Name;
    if(strict && mod!="erlang")continue;
    Term arg=row.Items[1];
    var actor=vm.Spawn(async context =>
    {
        try
        {
            var accepted=await vm.Modules.Call(context,mod,mod=="erlang"?"bump_reductions":"check",arg);
            errors.Add(Tuple(A("accepted"),arg,accepted));
        }
        catch(ErlangException ex)
        {
            errors.Add(Tuple(A(mod),arg,Tuple(A(ex.ExceptionClass),ex.Reason,ex.StackTraceTerm)));
        }
        return Nil.Value;
    });
    Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(15)));
}
File.WriteAllBytes(Path.Combine(data,$"{lane}-{name}.etf"),
    ExternalTermFormat.Encode(Tuple(Cons.From(observations),Cons.From(errors))));
Check(observations.Count==24 && errors.Count==(strict?8:16),"complete matrix");
if (strict)
{
    vm.AssertManagedOnly();
    Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Erlang.Runtime.Beam"),"interpreter loaded");
}
Console.WriteLine($"ok {lane} samples={observations.Count} invalid={errors.Count}");
