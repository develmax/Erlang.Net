namespace Erlang.Tests;

internal static class MinorHeapLimitChecks
{
    internal static async Task Run(ProcessRuntime runtime)
    {
        var deadline = ProcessInfoDefaultSubsetHostNames.Deadline;
        var setup = runtime.Spawn(async context =>
            await runtime.Modules.Call(
                context,
                "erlang",
                "system_flag",
                Term.A("min_heap_size"),
                Term.I(4096)
            ));
        if (!(await setup.Completion.WaitAsync(deadline)).Equals(Term.A("normal")))
            throw new InvalidOperationException("Could not set the minimum heap.");

        foreach (int threshold in new[] { 0, 1, 2, 65535 })
            foreach (int warmup in new[] { 0, 1, 2, 3 })
                foreach (int limit in new[] { 4500, 6500, 8370, 10000 })
                {
                    var child = runtime.Spawn(async context =>
                    {
                        var options = Term.List(Term.Tuple(Term.A("type"), Term.A("minor")));
                        await runtime.Modules.Call(
                            context,
                            "erlang",
                            "process_flag",
                            Term.A("fullsweep_after"),
                            Term.I(threshold)
                        );
                        var held = Cons.From(Enumerable.Range(1, 100).Select(i => (Term)Term.I(i)));
                        await runtime.Modules.Call(
                            context,
                            "erlang",
                            "put",
                            Term.A("hold"),
                            held
                        );
                        for (int i = 0; i < warmup; i++)
                            await runtime.Modules.Call(
                                context,
                                "erlang",
                                "garbage_collect",
                                context.Self,
                                options
                            );
                        var policy = new MapTerm(new Dictionary<Term, Term>
                        {
                            [Term.A("size")] = Term.I(limit),
                            [Term.A("error_logger")] = Term.A("false")
                        });
                        await runtime.Modules.Call(
                            context,
                            "erlang",
                            "process_flag",
                            Term.A("max_heap_size"),
                            policy
                        );
                        await runtime.Modules.Call(
                            context,
                            "erlang",
                            "garbage_collect",
                            context.Self,
                            options
                        );
                        var info = (TupleTerm)await runtime.Modules.Call(
                            context,
                            "erlang",
                            "process_info",
                            context.Self,
                            Term.A("garbage_collection")
                        );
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
        await CheckBinaryPromotion(runtime);
        await HeapNoticeChecks.Run(runtime);
    }

    private static async Task CheckBinaryPromotion(ProcessRuntime runtime)
    {
        foreach (int words in new[] { 0, 20000, 23210, 23211, 23212, 30000, 40000, 46421, 46422, 46423, 50000, 75000, 131072, 524288 })
        {
            var child = runtime.Spawn(async context =>
            {
                var options = Term.List(Term.Tuple(Term.A("type"), Term.A("minor")));
                var held = Cons.From(Enumerable.Range(1, 100).Select(i => (Term)Term.I(i)));
                await runtime.Modules.Call(
                    context,
                    "erlang",
                    "put",
                    Term.A("hold"),
                    held
                );
                await runtime.Modules.Call(context, "erlang", "garbage_collect");
                for (int step = 1; step <= 6; step++)
                {
                    if (step is 1 or 3)
                    {
                        var bytes = new byte[words * IntPtr.Size];
                        Array.Fill(bytes, (byte)(step == 1 ? 1 : 2));
                        await runtime.Modules.Call(
                            context,
                            "erlang",
                            "put",
                            Term.A(step == 1 ? "first" : "second"),
                            new BitString(bytes)
                        );
                    }
                    // OTP 29.2.1 sequences before and after each explicit request.
                    // Growth after the first sweep can absorb the second allocation.
                    var (before, after) = words switch
                    {
                        75000 or 524288 => ("120101", "201010"),
                        > 46422 => ("121010", "200101"),
                        46422 => ("012010", "120101"),
                        >= 23211 => ("012340", "123401"),
                        _ => ("012345", "123456")
                    };
                    await CheckCount(before[step - 1] - '0');
                    await runtime.Modules.Call(
                        context,
                        "erlang",
                        "garbage_collect",
                        context.Self,
                        options
                    );
                    await CheckCount(after[step - 1] - '0');
                    await CollectionDetailsChecks.Check(context, words, step);

                    async Task CheckCount(int expected)
                    {
                        var info = (TupleTerm)await runtime.Modules.Call(
                            context,
                            "erlang",
                            "process_info",
                            context.Self,
                            Term.A("garbage_collection")
                        );
                        var count = Cons.Items(info.Items[1]).Cast<TupleTerm>().Single(
                            pair => pair.Items[0].Equals(Term.A("minor_gcs"))).Items[1];
                        if (!count.Equals(Term.I(expected)))
                            throw new InvalidOperationException($"Words={words}, step={step}, expected={expected}, actual={count}");
                    }
                }

                return Nil.Value;
            });
            var reason = await child.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
            if (!reason.Equals(Term.A("normal")))
                throw new InvalidOperationException($"Binary promotion words={words}, exit={reason}");
        }
    }
}
