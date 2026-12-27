using Erlang;
using static Erlang.Term;

string lane=args[0], data=Path.GetFullPath(args[1]);
bool strict=lane=="strict";
if (lane is not ("strict" or "beam")) throw new ArgumentException(lane);
var reference=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,"oracle.etf")));
void Check(bool condition,string text)
{
    if (!condition) throw new InvalidOperationException($"{lane}: {text}");
}
void Equal(Term expected,Term actual) => Check(expected.Equals(actual), $"expected {expected}, got {actual}");
const string module="tracer_protocol";
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name=>name.StartsWith("Erlang.Runtime.PinnedOtp.",StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] {data,AppContext.BaseDirectory})
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(),"BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")),"engine");
}
var choices=new List<RuntimeModuleSelection> {
    RuntimeModuleSelection.Managed("erlang"),
    RuntimeModuleSelection.Managed("seq_trace"),
    RuntimeModuleSelection.Managed("erl_tracer")
};
if (!strict)
    choices.Add(RuntimeModuleSelection.BeamWithRegistryImports(module,
        File.ReadAllBytes(Path.Combine(data,module+".beam")),["erl_tracer"]));
var selection=new RuntimeLibrarySelection(choices);
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions(bootstrapFileSystem:true) {ManagedOnly=strict},CancellationToken.None);
var source=vm.LibrarySelection.Modules.Single(m=>m.Module=="erl_tracer");
Check(source is {Backend:RuntimeModuleBackend.Managed,InputSha256:null}
    && source.ManagedAssemblies.Single().ModuleVersionId==typeof(ErlTracerModule).Module.ModuleVersionId
    && source.Exports.Count==6 && source.NativePrimitives.Count==0,"source");
if (!strict) Check(vm.LibrarySelection.Modules.Single(m=>m.Module==module).Backend==RuntimeModuleBackend.Beam,"caller");
Exception? failure=null;
var rows = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
var observed = new List<Term>();
int errors=0;
int mismatches=0;
int events=0;
var actor=vm.Spawn(async context =>
{
    ValueTask<Term> Bif(string name,params Term[] values) => vm.Modules.Call(context,"erlang",name,values);
    ValueTask<Term> Seq(string name,params Term[] values) => vm.Modules.Call(context,"seq_trace",name,values);
    ValueTask<Term> Call(string name,params Term[] values) =>
        vm.Modules.Call(context, strict?"erl_tracer":module, strict && name=="metadata" ? "module_info":name,values);
    try
    {
        var self=context.Self;
        var dead=vm.Spawn(_=>ValueTask.FromResult<Term>(Nil.Value));
        Equal(A("normal"),await dead.Completion.WaitAsync(TimeSpan.FromSeconds(10)));
        var port=(PortTerm)await Bif("open_port",Tuple(A("spawn"),A("ram_file_drv")),List(A("binary")));
        Equal(Tuple(A("output"),I(0)),await Bif("port_info",port,A("output")));
        Equal(Nil.Value,await Call("metadata",A("nifs")));
        var information=Cons.Items(await Call("metadata")).Cast<TupleTerm>().ToArray();
        Check(information.Length==5,"metadata arity");
        foreach(var item in information) Equal(item.Items[1],await Call("metadata",item.Items[0]));
        Check(information[3].Items[1] is Cons,"managed compilation");
        Equal(source.NativeMd5,information[4].Items[1]);
        var stamps=new Dictionary<string,Term>();
        Term ConvertIds(Term value,bool encode)
        {
            if (encode)
            {
                if (value.Equals(self)) return A("$self");
                if (value.Equals(dead.Pid)) return A("$dead");
                if (value.Equals(port)) return A("$port");
            }
            else
            {
                if (value.Equals(A("$self"))) return self;
                if (value.Equals(A("$dead"))) return dead.Pid;
                if (value.Equals(A("$port"))) return port;
            }
            if (value is TupleTerm tuple) return Tuple(tuple.Items.Select(v=>ConvertIds(v,encode)).ToArray());
            if (value is MapTerm entries) return new MapTerm(entries.Entries.Select(entry=>
                new KeyValuePair<Term,Term>(ConvertIds(entry.Key,encode),ConvertIds(entry.Value,encode))));
            if (value is Cons cons) return new Cons(ConvertIds(cons.Head,encode),ConvertIds(cons.Tail,encode));
            return value;
        }
        Term Normalize(Term value,Term opts)
        {
            if (opts is not MapTerm map || !map.TryGet(A("timestamp"),out var stamp)) return value;
            string kind=((Atom)stamp!).Name;
            var fields=((TupleTerm)value).Items.ToArray();
            var current=fields[^1];
            Check(kind switch {
                "timestamp"=>current is TupleTerm {Items:[Integer mega,Integer sec,Integer micros]} && mega.Value>0
                    && sec.Value>=0 && sec.Value<1000000 && micros.Value>=0 && micros.Value<1000000,
                "strict_monotonic"=>current is TupleTerm {Items:[Integer,Integer]},
                "monotonic"=>current is Integer,
                _=>false
            },"timestamp structure");
            if(stamps.TryGetValue(kind,out var prev))
            {
                var earlier=prev is TupleTerm t ? ((Integer)t.Items[0]).Value : ((Integer)prev).Value;
                var now=current is TupleTerm u ? ((Integer)u.Items[0]).Value : ((Integer)current).Value;
                Check(earlier<=now, "timestamp regression");
                if (kind!="monotonic") Check(!prev.Equals(current),"repeated stamp");
                if (kind=="strict_monotonic")
                    Check(((Integer)((TupleTerm)prev).Items[1]).Value<((Integer)((TupleTerm)current).Items[1]).Value,
                        "strict unique regression");
            }
            stamps[kind]=current;
            fields[^1]=Tuple(A("checked"),stamp!);
            return Tuple(fields);
        }
        foreach (var row in rows)
        {
            if (observed.Count==rows.Length-3) Equal(A("true"),await Bif("port_close",port));
            string name=((Atom)row.Items[0]).Name;
            Term[] argv=Cons.Items(ConvertIds(row.Items[1],false)).ToArray();
            Term result;
            try
            {
                var answer=strict && name=="indirect" ? await Bif("apply",A("erl_tracer"),argv[0],argv[1])
                    : await Call(name,argv);
                result=Tuple(A("ok"),answer);
            }
            catch(ErlangException e)
            {
                errors++;
                var frames=Cons.Items(e.StackTraceTerm).Cast<TupleTerm>()
                    .Where(t=>t.Items[0] is Atom {Name:"erl_tracer" or "erlang"});
                result=Tuple(A(e.ExceptionClass),e.Reason,Cons.From(frames));
            }
            Term delivery=A("none");
            Term[]? trace=name=="trace" ? argv : name=="indirect" && argv[0].Equals(A("trace"))
                ? Cons.Items(argv[1]).ToArray():null;
            if(trace is not null)
            {
                if (trace[1].Equals(port))
                    delivery=await Bif("port_info",port,A("output"));
                else if (trace[1].Equals(self) &&
                    !(trace[4] is MapTerm m && m.TryGet(A("timestamp"),out var mode) && mode is Atom {Name:"bad_option" or "false"}))
                {
                    var msg=await context.ReceiveAsync<Term>(v=>v,TimeSpan.FromSeconds(5))
                        ?? throw new TimeoutException($"event {observed.Count+1}");
                    delivery=Normalize(msg,trace[4]);
                }
            }
            if(!delivery.Equals(A("none"))) events++;
            Term actual=ConvertIds(Tuple(row.Items[0],List(argv),result,delivery),true);
            observed.Add(actual);
            if (!actual.Equals(row))
            {
                mismatches++;
                Console.Error.WriteLine($"case {observed.Count}: expected {row}, observed {actual}");
            }
        }
        Equal(Tuple(A("message_queue_len"),I(0)),await Bif("process_info",self,A("message_queue_len")));
        var received=new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tracer=vm.Spawn(async ctx=>
        {
            var value=await ctx.ReceiveAsync<Term>(v=>v,TimeSpan.FromSeconds(10));
            received.SetResult(value??Nil.Value);
            return Nil.Value;
        });
        Equal(A("false"),await Seq("set_system_tracer",Tuple(A("erl_tracer"),tracer.Pid)));
        Equal(tracer.Pid,await Seq("get_system_tracer"));
        Equal(I(0),await Seq("set_token",A("label"),I(73)));
        Equal(A("false"),await Seq("set_token",A("print"),A("true")));
        Equal(A("ok"),await Seq("print",A("event")));
        Equal(Tuple(I(4),I(73),I(1),self,I(0)),await Seq("get_token"));
        Equal(A("true"),await Seq("reset_trace"));
        Equal(Tuple(A("seq_trace"),I(73),Tuple(A("print"),Tuple(I(0),I(1)),self,Nil.Value,A("event"))),
            await received.Task.WaitAsync(TimeSpan.FromSeconds(15)));
        Equal(A("normal"),await tracer.Completion.WaitAsync(TimeSpan.FromSeconds(10)));
        await Seq("set_system_tracer",A("false"));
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
File.WriteAllBytes(Path.Combine(data,$"{lane}.etf"),ExternalTermFormat.Encode(Tuple(reference.Items[0],Cons.From(observed))));
if (failure is not null) throw new InvalidOperationException(lane,failure);
Check(observed.Count==rows.Length && mismatches==0,$"{mismatches} differences in {observed.Count}/{rows.Length} cases");
Check(rows.Length==233 && errors==7 && events==67,"oracle shape");
if (strict) vm.AssertManagedOnly();
Console.WriteLine($"ok {lane} rows={rows.Length} errors={errors} events={events}");
