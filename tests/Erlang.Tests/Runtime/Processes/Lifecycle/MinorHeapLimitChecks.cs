namespace Erlang.Tests;

internal static class MinorHeapLimitChecks
{
    internal static async Task Run(ProcessRuntime runtime)
    {
        var deadline = ProcessInfoDefaultSubsetHostNames.Deadline;
        var setup = runtime.Spawn(async context =>
            await runtime.Modules.Call(context, "erlang", "system_flag", Term.A("min_heap_size"), Term.I(4096)));
        if (!(await setup.Completion.WaitAsync(deadline)).Equals(Term.A("normal")))
            throw new InvalidOperationException("Could not set the minimum heap.");

        foreach (int threshold in new[] { 0, 1, 2, 65535 })
        foreach (int warmup in new[] { 0, 1, 2, 3 })
        foreach (int limit in new[] { 4500, 6500, 8370, 10000 })
        {
            var child = runtime.Spawn(async context =>
            {
                var options = Term.List(Term.Tuple(Term.A("type"), Term.A("minor")));
                await runtime.Modules.Call(context, "erlang", "process_flag", Term.A("fullsweep_after"), Term.I(threshold));
                var held = Cons.From(Enumerable.Range(1, 100).Select(i => (Term)Term.I(i)));
                await runtime.Modules.Call(context, "erlang", "put", Term.A("hold"), held);
                for (int i = 0; i < warmup; i++)
                    await runtime.Modules.Call(context, "erlang", "garbage_collect", context.Self, options);
                var policy = new MapTerm(new Dictionary<Term, Term>
                {
                    [Term.A("size")] = Term.I(limit),
                    [Term.A("error_logger")] = Term.A("false")
                });
                await runtime.Modules.Call(context, "erlang", "process_flag", Term.A("max_heap_size"), policy);
                await runtime.Modules.Call(context, "erlang", "garbage_collect", context.Self, options);
                var info = (TupleTerm)await runtime.Modules.Call(context, "erlang", "process_info",
                    context.Self, Term.A("garbage_collection"));
                var count = Cons.Items(info.Items[1]).Cast<TupleTerm>().Single(
                    pair => pair.Items[0].Equals(Term.A("minor_gcs"))).Items[1];
                if (!count.Equals(Term.I(warmup % (threshold + 1))))
                    throw new InvalidOperationException($"Unexpected minor count {count}");

                return Nil.Value;
            });
            var reason = await child.Completion.WaitAsync(deadline);
            bool full = warmup % (threshold + 1) == 0;
            bool hadOldHeap = full && threshold > 0 && warmup > 0;
            bool killed = limit == 4500 || (full && limit == 6500) || (hadOldHeap && limit == 8370);
            if (!reason.Equals(Term.A(killed ? "killed" : "normal")))
                throw new InvalidOperationException($"Threshold={threshold}, warmup={warmup}, limit={limit}, exit={reason}");
        }
    }
}
