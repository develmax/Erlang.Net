using Erlang;
using System.Numerics;
using System.Reflection;
using static Erlang.Term;

string lane = args[0], data = Path.GetFullPath(args[1]), mode = args[2];
bool strict = lane == "strict";
if (lane is not ("strict" or "beam")) throw new ArgumentException(lane);
RuntimeTimeWarpMode warp = mode switch
{
    "multi_time_warp" => RuntimeTimeWarpMode.MultiTimeWarp,
    "single_time_warp" => RuntimeTimeWarpMode.SingleTimeWarp,
    "no_time_warp" => RuntimeTimeWarpMode.NoTimeWarp,
    _ => throw new ArgumentException(mode)
};
var reference = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(data,mode+".etf")));
var invalid = Cons.Items(reference.Items[1]).Cast<TupleTerm>().ToArray();
int expectedSignals = Cons.Items(reference.Items[6]).Count();
TimeSpan deadline = TimeSpan.FromSeconds(15);
void Check(bool condition, string explanation)
{
    if (!condition) throw new InvalidOperationException($"{lane} {mode}: {explanation}");
}
void Equal(Term expected, Term actual)
{
    Check(expected.Equals(actual),$"expected {expected}, got {actual}");
}
Check(invalid.Length == 14 && expectedSignals == (warp == RuntimeTimeWarpMode.SingleTimeWarp ? 6 : 0),"oracle shape");
const string module = "clock_protocol";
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
var options = warp == RuntimeTimeWarpMode.MultiTimeWarp
    ? new RuntimeLibraryStartupOptions { ManagedOnly = strict }
    : new RuntimeLibraryStartupOptions { ManagedOnly = strict, TimeWarpMode = warp };
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection,options,CancellationToken.None);
var source = vm.LibrarySelection.Modules.Single();
Check(strict ? source is { Module: "erlang", Backend: RuntimeModuleBackend.Managed, InputSha256: null }
    : source is { Module: module, Backend: RuntimeModuleBackend.Beam, InputSha256: not null }, "source");
Exception? failure = null;
var actor = vm.Spawn(async context =>
{
    ValueTask<Term> Bif(string name, params Term[] values) => vm.Modules.Call(context,"erlang",name,values);
    async Task<Term> State(ProcessContext owner) => Tuple(
        await vm.Modules.Call(owner,"erlang","system_info",A("time_warp_mode")),
        await vm.Modules.Call(owner,"erlang","system_info",A("time_offset")));
    ValueTask<Term> Live() => Bif("process_info",context.Self,List(A("monitors"),A("priority_messages")));
    ValueTask<Term> FinalizeOffset(Term value) => Bif("system_flag",A("time_offset"),value);
    try
    {
        if (!strict)
        {
            var observed = (TupleTerm)await vm.Modules.Call(context,module,"run");
            for (int i = 0; i < reference.Items.Count; i++) Equal(reference.Items[i],observed.Items[i]);
            return Nil.Value;
        }
        Equal(reference.Items[0],await State(context));
        foreach (var row in invalid)
        {
            try
            {
                await FinalizeOffset(row.Items[0]);
                throw new InvalidOperationException($"accepted invalid value {row.Items[0]}");
            }
            catch (ErlangException error)
            {
                Equal(row.Items[1],Tuple(A(error.ExceptionClass),error.Reason,error.StackTraceTerm));
            }
            Equal(row.Items[2],await State(context));
        }
        Term tag = Tuple(A("custom"),Term.String("clock"));
        Term target = A("clock_service"), kind = A("time_offset");
        Term[] refs = [
            await Bif("monitor",kind,target),
            await Bif("monitor",kind,target,List(Tuple(A("tag"),tag))),
            await Bif("monitor",kind,target,List(A("priority"))),
            await Bif("monitor",kind,target,List(Tuple(A("alias"),A("reply_demonitor")))),
            await Bif("monitor",kind,target,List(Tuple(A("alias"),A("explicit_unalias")))),
            await Bif("monitor",kind,target,List(Tuple(A("alias"),A("demonitor"))))
        ];
        Equal(reference.Items[2],await Live());
        Equal(reference.Items[3],await FinalizeOffset(A("finalize")));
        Equal(reference.Items[4],await State(context));
        var offset = (Integer)await Bif("time_offset");
        Equal(reference.Items[5],await FinalizeOffset(A("finalize")));
        var tags = Cons.Items(reference.Items[6]).ToArray();
        if (expectedSignals > 0)
        {
            int[] order = [2,0,1,3,4,5];
            for (int i = 0; i < order.Length; i++)
            {
                Term expected = Tuple(tags[i],refs[order[i]],kind,target,offset);
                Term message = await context.ReceiveAsync<Term>(value => value, deadline) ?? throw new TimeoutException();
                Equal(expected,message);
            }
        }
        Equal(reference.Items[2],await Live());
        async Task TryAlias(int index, bool active)
        {
            var value = vm.MakeReference();
            Equal(value,await Bif("send",refs[index],value));
            var sent = await context.ReceiveAsync<Term>(item=>item,TimeSpan.Zero);
            Check(active ? value.Equals(sent) : sent is null,$"alias {index} expected active={active} got {sent}");
        }
        foreach (int index in new[] {3,4,5,4,5}) await TryAlias(index,true);
        Equal(A("true"),await Bif("unalias",refs[4]));
        Equal(A("true"),await Bif("demonitor",refs[5],List(A("flush"),A("info"))));
        Equal(A("false"),await Bif("demonitor",refs[3],List(A("flush"),A("info"))));
        foreach (int index in new[] {3,4,5}) await TryAlias(index,false);
        foreach (int index in new[] {0,1,2,4})
            Equal(A("true"),await Bif("demonitor",refs[index],List(A("flush"),A("info"))));
        Equal(Tuple(A("message_queue_len"),I(0)),await Bif("process_info",context.Self,A("message_queue_len")));
        Equal(reference.Items[7],await Live());
        var t0 = ((Integer)await Bif("monotonic_time")).Value;
        var current = ((Integer)await Bif("system_time")).Value;
        var t1 = ((Integer)await Bif("monotonic_time")).Value;
        Check(current >= t0 + offset.Value && current <= t1 + offset.Value + 1,"monotonic/system/offset consistency");
        var inherited = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        var child = vm.Spawn(async other =>
        {
            inherited.TrySetResult(Tuple(await State(other),await vm.Modules.Call(other,"erlang","time_offset")));
            return Nil.Value;
        });
        Equal(A("normal"),await child.Completion.WaitAsync(deadline));
        Equal(Tuple(reference.Items[4],offset),await inherited.Task.WaitAsync(deadline));
    }
    catch (Exception error)
    {
        failure = error;
        if (error is ErlangException guest) Console.Error.WriteLine($"{guest.ExceptionClass}:{guest.Reason} {guest.StackTraceTerm}");
    }
    return Nil.Value;
});
Equal(A("normal"),await actor.Completion.WaitAsync(TimeSpan.FromSeconds(60)));
if (failure is not null) throw new InvalidOperationException(mode,failure);
bool observe = args.Length == 4 && args[3] == "--observe-correction";
if (observe)
{
    Check(strict && warp == RuntimeTimeWarpMode.MultiTimeWarp, "correction profile");
    // Only this test VM receives a simulated large difference. The OS clock and the
    // runtime's timer interval remain untouched. The second notification must come
    // from the actual periodic callback sampling the host wall clock.
    var feed = typeof(ProcessRuntime).GetMethod("CorrectTimeOffset", BindingFlags.NonPublic | BindingFlags.Instance)!
        .CreateDelegate<Action<BigInteger>>(vm);
    var watch = vm.Spawn(async context =>
    {
        ValueTask<Term> Bif(string name, params Term[] values) => vm.Modules.Call(context,"erlang",name,values);
        async Task<BigInteger> Offset() => ((Integer)await Bif("time_offset",A("nanosecond"))).Value;
        var id = await Bif("monitor",A("time_offset"),A("clock_service"));
        async Task Notice()
        {
            var message = await context.ReceiveAsync<Term>(v=>v,TimeSpan.FromSeconds(90)) ?? throw new TimeoutException();
            Equal(Tuple(A("CHANGE"),id,A("time_offset"),A("clock_service"),await Bif("time_offset")),message);
        }
        try
        {
            var before = await Offset();
            var shifted = before + 30_000_000_000L;
            feed(shifted);
            await Notice();
            Check(await Offset() == shifted,"initial shift");
            await Notice();
            var after = await Offset();
            Check(BigInteger.Abs(after-before) < 1_000_000_000L,"periodic sample");
            Equal(A("true"),await Bif("demonitor",id,List(A("flush"),A("info"))));
        }
        catch (Exception error)
        {
            failure = error;
        }
        return Nil.Value;
    });
    Equal(A("normal"),await watch.Completion.WaitAsync(TimeSpan.FromSeconds(100)));
    if (failure is not null) throw new InvalidOperationException("clock correction",failure);
}
if (strict) vm.AssertManagedOnly();
Console.WriteLine($"ok {lane} mode={mode} first={reference.Items[3]} next={reference.Items[5]} invalid={invalid.Length} signals={expectedSignals}" +
    (observe ? " synthetic=1 periodic=1" : ""));
