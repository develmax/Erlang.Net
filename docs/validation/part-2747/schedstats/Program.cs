using Erlang;
using System.Numerics;
using static Erlang.Term;

string lane=args[0], data=Path.GetFullPath(args[1]);
bool strict=lane=="strict";
if (lane is not ("strict" or "beam")) throw new ArgumentException(lane);
int n=int.Parse(args[2]);
var reference=(TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,n+".etf")));
void Check(bool condition,string text)
{
    if (!condition) throw new InvalidOperationException($"{lane} {n}: {text}");
}
void Equal(Term expected,Term actual) => Check(expected.Equals(actual), $"expected {expected}, got {actual}");
var empty=reference.Items[1];
var invalid=Cons.Items(reference.Items[2]).Cast<TupleTerm>().ToArray();
Check(n is 1 or 2 && invalid.Length==17,"oracle shape");
Equal(I(n),reference.Items[0]);
const string module="schedstats_protocol";
if (strict)
{
    Check(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames()
        .Any(name=>name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)), "embedded resources");
    foreach (string path in new[] { data, AppContext.BaseDirectory })
        Check(!Directory.EnumerateFiles(path,"*.beam",SearchOption.AllDirectories).Any(), "BEAM file");
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"Erlang.Runtime.Beam.dll")), "engine");
}
var selection = strict
    ? new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang")])
    : new RuntimeLibrarySelection([RuntimeModuleSelection.BeamWithRegistryImports(module,
        File.ReadAllBytes(Path.Combine(data,module+".beam")),[])]);
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions {ManagedOnly=strict},CancellationToken.None);
var source=vm.LibrarySelection.Modules.Single();
Check(strict ? source is {Module:"erlang",Backend:RuntimeModuleBackend.Managed,InputSha256:null}
    : source is {Module:module,Backend:RuntimeModuleBackend.Beam,InputSha256:not null},"source");
Exception? failure=null;
TupleTerm? result=null;
var actor=vm.Spawn(async context =>
{
    ValueTask<Term> Bif(string name,params Term[] args) => vm.Modules.Call(context,"erlang",name,args);
    ValueTask<Term> Flag(Term value) => Bif("system_flag",A("scheduling_statistics"),value);
    async Task Set(string action) => Equal(A("true"), await Flag(A(action)));
    async Task Yield() => Equal(A("true"),await Bif("yield"));
    async Task Priority(string previous,string next) => Equal(A(previous),await Bif("process_flag",A("priority"),A(next)));
    async Task Bind(int previous,int next)
    {
        Equal(I(previous),await Bif("process_flag",A("scheduler"),I(next)));
        if (next>0) Equal(I(next),await Bif("system_info",A("scheduler_id")));
    }
    ValueTask<Term> Total() => Bif("system_info",A("total_scheduling_statistics"));
    ValueTask<Term> Window() => Bif("system_info",A("scheduling_statistics"));
    async Task<TupleTerm> Snapshot()
    {
        Term total = await Total();
        Equal(total,await Total());
        Term window=await Window();
        Equal(empty,await Window());
        Equal(total,await Total());
        return Tuple(total,window);
    }
    async Task<Term> Invalid(Term value)
    {
        try
        {
            await Flag(value);
            throw new InvalidOperationException($"accepted {value}");
        }
        catch (ErlangException error)
        {
            return Tuple(A(error.ExceptionClass),error.Reason,error.StackTraceTerm);
        }
    }
    try
    {
        if (!strict)
        {
            result=(TupleTerm)await vm.Modules.Call(context,module,"run");
            return Nil.Value;
        }
        Equal(I(n),await Bif("system_info",A("schedulers_online")));
        await Bind(0,1);
        await Priority("normal","max");
        await Yield();
        var initial=Tuple(empty,empty);
        Equal(initial,await Snapshot());
        var errors=new List<Term>();
        foreach (var row in invalid)
        {
            var observed=await Invalid(row.Items[0]);
            Equal(row.Items[1],observed);
            errors.Add(Tuple(row.Items[0],observed));
        }
        Equal(initial,await Snapshot());
        await Set("enable"); await Set("enable"); await Set("clear");
        Equal(invalid.Single(row=>row.Items[0].Equals(A("reset"))).Items[1],await Invalid(A("reset")));
        await Yield(); await Yield();
        await Priority("max","high"); await Bind(1,n); await Yield();
        await Priority("high","normal"); await Yield();
        await Priority("normal","low"); await Yield();
        await Set("disable"); await Set("disable");
        var first=await Snapshot();
        Equal(first.Items[0],first.Items[1]);
        await Bind(n,1); await Yield();
        Equal(Tuple(first.Items[0],empty),await Snapshot());
        await Set("enable"); await Yield(); await Set("disable");
        var second=await Snapshot();
        await Bind(1,n);
        await Set("enable"); await Set("clear"); await Yield(); await Set("disable");
        var last=await Snapshot();
        Equal(last.Items[0],last.Items[1]);
        await Set("clear");
        Equal(initial,await Snapshot());
        await Priority("low","normal"); await Bind(n,0);
        result=Tuple(I(n),empty,Cons.From(errors),first.Items[0],second,last.Items[0]);
    }
    catch (Exception error)
    {
        failure=error;
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass} {guest.Reason} {guest.StackTraceTerm}");
    }
    return Nil.Value;
});
Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(30)));
if (failure is not null) throw new InvalidOperationException(lane,failure);
if (result is null) throw new InvalidOperationException("actor did not finish");
File.WriteAllBytes(Path.Combine(data,$"{lane}-{n}.etf"),ExternalTermFormat.Encode(result));
for (int i=0;i<3;i++) Equal(reference.Items[i],result.Items[i]);
string[] labels=["process_max","process_high","process_normal","process_low","port"];
(BigInteger Executed,BigInteger Migrated)[] Read(Term value)
{
    var rows=Cons.Items(value).Cast<TupleTerm>().ToArray();
    Check(rows.Length==labels.Length,"row count");
    return rows.Select((row,i)=>
    {
        Check(row.Items.Count==3,"row arity");
        Equal(A(labels[i]),row.Items[0]);
        var executed=((Integer)row.Items[1]).Value;
        var migrated=((Integer)row.Items[2]).Value;
        Check(migrated>=0 && executed>=migrated,"counter bounds");
        return (executed,migrated);
    }).ToArray();
}
void Validate(TupleTerm value)
{
    Check(Read(value.Items[1]).All(pair=>pair==(0,0)),"initial state");
    var first=Read(value.Items[3]);
    var pair=(TupleTerm)value.Items[4];
    var total=Read(pair.Items[0]);
    var window=Read(pair.Items[1]);
    var last=Read(value.Items[5]);
    Check(first[0].Executed>=2 && first[0].Migrated==0, "maximum");
    Check(first[1].Executed>0 && first[1].Migrated==n-1, "high");
    Check(first[2].Executed>0 && first[3].Executed>0 && first[3].Migrated==0, "normal and low");
    Check(window[3].Executed>0 && window[3].Migrated==n-1, "migration after disabled work");
    Check(last[3].Executed>0 && last[3].Migrated==n-1, "migration after clear");
    for (int i=0;i<labels.Length;i++)
        Check(total[i]==(first[i].Executed+window[i].Executed,first[i].Migrated+window[i].Migrated),"cumulative "+labels[i]);
    Console.Error.WriteLine($"first={value.Items[3]} second={pair} last={value.Items[5]}");
}
Validate(reference);
Validate(result);
if (strict) vm.AssertManagedOnly();
Console.WriteLine($"ok {lane} lanes={n} invalid={invalid.Length}");
