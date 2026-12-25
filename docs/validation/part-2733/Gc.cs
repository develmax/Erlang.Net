using Erlang;
using Erlang.Otp;

await using var runtime = new ProcessRuntime(2);
OtpModules.Register(runtime.Modules);
var timeout = TimeSpan.FromSeconds(10);
foreach (int n in new[] {0,1,10,100})
{
    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var erased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    runtime.Modules.Register("probe","run"+n,0,async (ctx,args) =>
    {
        var child = (ProcessContext)ctx;
        var list = Cons.From(Enumerable.Range(1,n).Select(i => (Term)Term.I(i)));
        await runtime.Modules.Call(child,"erlang","put",Term.A("hold"),list);
        ready.SetResult();
        _ = await child.ReceiveAsync(t => t.Equals(Term.A("erase")) ? t : null,timeout) ?? throw new TimeoutException();
        var previous = await runtime.Modules.Call(child,"erlang","erase",Term.A("hold"));
        if (!previous.Equals(list)) throw new InvalidOperationException("Promoted value changed");
        erased.SetResult();
        return await child.ReceiveAsync(t => t,timeout) ?? throw new TimeoutException();
    });
    var observer = runtime.Spawn(async c =>
    {
        var pair = (TupleTerm)await runtime.Modules.Call(c,"erlang","spawn_opt",Term.A("probe"),Term.A("run"+n),Nil.Value,
            Term.List(Term.A("monitor"),Term.Tuple(Term.A("min_heap_size"),Term.I(4096)),Term.Tuple(Term.A("fullsweep_after"),Term.I(2))));
        var pid = (Pid)pair.Items[0];
        await ready.Task.WaitAsync(timeout);
        async Task Sample(string type)
        {
            var ok = await runtime.Modules.Call(c,"erlang","garbage_collect",pid,Term.List(Term.Tuple(Term.A("type"),Term.A(type))));
            if (!ok.Equals(Term.A("true"))) throw new Exception("Failed GC");
            var info = await runtime.Modules.Call(c,"erlang","process_info",pid,Term.List(Term.A("garbage_collection"),
                Term.A("garbage_collection_info"),Term.A("heap_size"),Term.A("total_heap_size")));
            var entries = Cons.Items(info).Cast<TupleTerm>().ToArray();
            var fields = entries.Take(2).SelectMany(x => Cons.Items(x.Items[1])).Cast<TupleTerm>()
                .ToDictionary(x => ((Atom)x.Items[0]).Name,x => x.Items[1]);
            var heap = ((Integer)fields["old_heap_block_size"]).Value + ((Integer)fields["heap_block_size"]).Value;
            if (!entries[2].Items[1].Equals(fields["heap_block_size"]) ||
                !entries[3].Items[1].Equals(new Integer(heap + ((Integer)fields["mbuf_size"]).Value)))
                throw new InvalidOperationException("Inconsistent generation capacity");
            var keys = new[]{"old_heap_block_size","old_heap_size","heap_block_size","recent_size","heap_size"};
            Console.WriteLine($"{n} {type} {fields["minor_gcs"]} [{string.Join(",",keys.Select(k=>fields[k].ToString()))}]");
        }
        foreach (string type in new[]{"major","minor","minor","minor","minor"}) await Sample(type);
        runtime.Send(pid,Term.A("erase"));
        await erased.Task.WaitAsync(timeout);
        await Sample("minor");
        await Sample("major");
        runtime.Send(pid,Term.A("stop"));
        return await c.ReceiveAsync(t=>t is TupleTerm {Items.Count:5} msg && msg.Items[1].Equals(pair.Items[1]) &&
            msg.Items[4].Equals(Term.A("normal")) ? msg : null,timeout) ?? throw new TimeoutException();
    });
    var reason = await observer.Completion.WaitAsync(timeout);
    if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());
}
