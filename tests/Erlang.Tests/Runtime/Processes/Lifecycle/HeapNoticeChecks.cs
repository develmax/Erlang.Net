namespace Erlang.Tests;

internal static class HeapNoticeChecks
{
    internal static async Task Run(ProcessRuntime runtime)
    {
        var deadline = ProcessInfoDefaultSubsetHostNames.Deadline;
        var observer = runtime.Spawn(async logger =>
        {
            await runtime.Modules.Call(
                logger,
                "erlang",
                "system_flag",
                Term.A("system_logger"),
                logger.Self
            );
            foreach (int threshold in new[] { 0, 1, 2, 65535 })
                foreach (int limit in new[] { 4185, 4500, 6500, 8370 })
                    foreach (string type in new[] { "major", "minor" })
                    {
                        var child = runtime.Spawn(async context =>
                        {
                            await runtime.Modules.Call(
                                context,
                                "erlang",
                                "process_flag",
                                Term.A("fullsweep_after"),
                                Term.I(threshold)
                            );
                            var policy = new MapTerm(new Dictionary<Term, Term>
                            {
                                [Term.A("size")] = Term.I(limit),
                                [Term.A("kill")] = Term.A("false")
                            });
                            await runtime.Modules.Call(
                                context,
                                "erlang",
                                "process_flag",
                                Term.A("max_heap_size"),
                                policy
                            );
                            var held = Cons.From(Enumerable.Range(1, 100).Select(i => (Term)Term.I(i)));
                            await runtime.Modules.Call(
                                context,
                                "erlang",
                                "put",
                                Term.A("hold"),
                                held
                            );
                            var options = Term.List(Term.Tuple(Term.A("type"), Term.A(type)));
                            for (int i = 0; i < 4; i++)
                                await runtime.Modules.Call(
                                    context,
                                    "erlang",
                                    "garbage_collect",
                                    context.Self,
                                    options
                                );

                            return Nil.Value;
                        });
                        var reason = await child.Completion.WaitAsync(deadline);
                        if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());
                        runtime.Send(logger.Self, Term.A("finished"));
                        int count = 0;
                        while (true)
                        {
                            var message = await logger.ReceiveAsync(term => term, deadline);
                            if (message is Atom { Name: "finished" }) break;
                            if (message is not TupleTerm { Items: [Atom { Name: "log" }, Atom { Name: "error" }, _, var args, MapTerm] })
                                throw new InvalidOperationException("Missing heap notice");
                            var fields = Cons.Items(args).ToArray();
                            if (fields.Length != 8 || !fields[0].Equals(child.Pid) || !fields[1].Equals(Term.I(limit))
                                || fields[2] is not Integer total || total.Value <= limit
                                || !fields[3].Equals(Term.A("false")) || !fields[4].Equals(Term.A("true"))
                                || !CollectionDetailsChecks.HasLayout(fields[6]))
                                throw new InvalidOperationException("Invalid heap notice");
                            var info = Cons.Items(fields[6]).Cast<TupleTerm>()
                                .ToDictionary(pair => ((Atom)pair.Items[0]).Name, pair => pair.Items[1]);
                            if (!info["heap_block_size"].Equals(Term.I(8370)) ||
                                (count == 0 && limit == 4185 && (!info["recent_size"].Equals(Term.I(0)) ||
                                    !info["old_heap_size"].Equals(Term.I(0)))))
                                throw new InvalidOperationException($"Expected pre-sweep heap notice, got {fields[6]}");
                            count++;
                        }
                        int expected = type == "major" || threshold == 0 ? (limit < 8370 ? 4 : 0)
                            : limit switch
                            {
                                4185 => 5,
                                4500 => 4,
                                6500 => threshold > 2 ? 1 : 2,
                                _ => threshold > 2 ? 0 : 1
                            };
                        if (count != expected)
                            throw new InvalidOperationException($"Threshold={threshold}, limit={limit}, type={type}, notices={count}");
                    }

            return Nil.Value;
        });
        var result = await observer.Completion.WaitAsync(deadline);
        if (!result.Equals(Term.A("normal"))) throw new InvalidOperationException(result.ToString());
    }
}
