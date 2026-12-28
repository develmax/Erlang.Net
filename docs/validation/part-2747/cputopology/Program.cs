using Erlang;
using static Erlang.Term;

string lane=args[0], data=Path.GetFullPath(args[1]);
bool strict=lane=="strict";
string profile=args[2];
var mapping=profile switch
{
    "w"=>RuntimeWarningMapping.Warning, "i"=>RuntimeWarningMapping.Info, "e"=>RuntimeWarningMapping.Error,
    _=>throw new ArgumentException(profile)
};
if (lane is not ("strict" or "beam")) throw new ArgumentException(lane);
var reference=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,profile+".etf")));
void Check(bool condition,string text)
{
    if (!condition) throw new InvalidOperationException($"{lane}: {text}");
}
void Equal(Term expected,Term actual) => Check(expected.Equals(actual), $"expected {expected}, got {actual}");
const string module="topology_protocol";
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name=>name.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] {data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(),"BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"engine");
}
var selection = strict
    ? new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang")])
    : new RuntimeLibrarySelection([RuntimeModuleSelection.BeamWithRegistryImports(module,
        File.ReadAllBytes(Path.Combine(data,module+".beam")),[])]);
bool registry=profile!="w";
Check(!registry || strict,"registry profile");
await using var vm=registry ? new ProcessRuntime(new ProcessRuntimeOptions(mapping) { ManagedOnly=true })
    : await ProcessRuntime.CreateWithOptionsAsync(selection,new RuntimeLibraryStartupOptions {ManagedOnly=strict},CancellationToken.None);
if (!registry)
{
    var source=vm.LibrarySelection.Modules.Single();
    Check(strict ? source is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null}
        : source is {Module:module,Backend:RuntimeModuleBackend.Beam,InputSha256:not null},"source");
}
Exception? failure=null;
var rows = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
var observed = new List<Term>();
int errors=0;
int mismatches=0;
int warnings=0;
var actor=vm.Spawn(async context =>
{
    ValueTask<Term> Bif(string name,params Term[] values) => vm.Modules.Call(context,"erlang",name,values);
    ValueTask<Term> Call(string name,params Term[] values) => vm.Modules.Call(context,strict?"erlang":module,name,values);
    ValueTask<Term> Flag(Term key, Term value) => Call("system_flag",key,value);
    ValueTask<Term> Info(Term key) => Call("system_info",key);
    try
    {
        var inner=A("internal_cpu_topology");
        var outer=A("cpu_topology");
        var logger=A("system_logger");
        Term previousLogger=await Flag(logger,context.Self);
        Term used=await Info(Tuple(inner,A("used")));
        Equal(used,await Info(Tuple(inner,A("detected"))));
        Equal(used,await Flag(inner,reference.Items[0]));
        Equal(reference.Items[0],await Info(Tuple(inner,A("defined"))));
        foreach (var row in rows)
        {
            Term key=row.Items[0], value=row.Items[1], result;
            try
            {
                result=Tuple(A("ok"),key.Equals(A("set_cpu_topology"))
                    ? await Call("set_cpu_topology",value) : await Flag(key,value));
            }
            catch (ErlangException error)
            {
                errors++;
                var frames=Cons.Items(error.StackTraceTerm).Cast<TupleTerm>().Where(t=>t.Items[0].Equals(A("erlang")));
                result=Tuple(A(error.ExceptionClass),error.Reason,Cons.From(frames));
            }
            var defined=await Info(Tuple(inner,A("defined")));
            var reported=await Info(Tuple(outer,A("defined")));
            if (defined.Equals(A("undefined"))) Equal(defined,reported);
            else
            {
                Equal(defined,await Info(Tuple(inner,A("used"))));
                Equal(reported,await Info(outer));
            }
            Term notice=A("none");
            if (key.Equals(outer))
            {
                var message=(TupleTerm)(await context.ReceiveAsync<Term>(v=>v,TimeSpan.FromSeconds(5))
                    ?? throw new TimeoutException("missing warning"));
                Check(message.Items.Count==5,"notice arity");
                Equal(A("log"),message.Items[0]);
                var meta=(MapTerm)message.Items[4];
                Equal(context.Self,meta.Get(A("pid")));
                Equal(await Bif("group_leader"),meta.Get(A("gl")));
                Check(meta.Entries.Count==4 && ((Integer)meta.Get(A("time"))).Value>0,"notice metadata");
                notice=Tuple(message.Items[1],message.Items[2],Cons.Items(message.Items[3]).Single(),meta.Get(A("error_logger")));
                warnings++;
            }
            var actual=Tuple(key,value,result,Tuple(defined,reported),notice);
            observed.Add(actual);
            if (!actual.Equals(row))
            {
                mismatches++;
                for(int i=2;i<5;i++)
                    if (!row.Items[i].Equals(actual.Items[i]))
                        Console.Error.WriteLine($"case {observed.Count} {key} {value} field {i}: expected {row.Items[i]}, observed {actual.Items[i]}");
            }
        }
        Equal(Tuple(A("message_queue_len"),I(0)),await Bif("process_info",context.Self,A("message_queue_len")));
        Equal(used,await Info(Tuple(inner,A("used"))));
        Equal(context.Self,await Flag(logger,previousLogger));
    }
    catch (Exception error)
    {
        failure=error;
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
    }
    return Nil.Value;
});
Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(120)));
File.WriteAllBytes(Path.Combine(data,$"{lane}-{profile}.etf"),ExternalTermFormat.Encode(Tuple(reference.Items[0],Cons.From(observed))));
if (failure is not null) throw new InvalidOperationException(lane,failure);
Check(observed.Count==rows.Length && mismatches==0,$"{mismatches} differences in {observed.Count}/{rows.Length} cases");
Check(rows.Length==84 && warnings==33 && errors==50,"oracle shape");
if (strict) vm.AssertManagedOnly();
Console.WriteLine($"ok {lane} profile={profile} rows={rows.Length} warnings={warnings} errors={errors}");
