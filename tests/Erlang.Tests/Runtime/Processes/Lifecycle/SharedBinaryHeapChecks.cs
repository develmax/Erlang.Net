using System.Reflection;

namespace Erlang.Tests;

internal static class SharedBinaryHeapChecks
{
    internal static async Task Run()
    {
        var options = new ProcessRuntimeOptions();
        typeof(ProcessRuntimeOptions).GetProperty("OwnedTermsPilot506", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(options, true);
        await using var runtime = new ProcessRuntime(options);
        await CheckMajorBoundary();
        await using (var isolated = new ProcessRuntime(options))
            await MinorHeapLimitChecks.Run(isolated);
        var binary = new BitString(new byte[1048576]);
        // A slice above the heap-binary threshold retains the entire backing.
        // Sending a tuple with two occurrences creates two recipient BinRefs.
        foreach (string mode in new[] { "hold", "on_heap", "off_heap" })
            foreach (var (value, headers) in new (Term, int)[]
            {
            (binary, 1), (binary.SliceBits(8, 800), 1),
            (Term.Tuple(binary, binary), 2), (binary.SliceBits(8, 256), 0)
            })
            {
                foreach (var (shared, size) in new[] { (false, 10000), (true, 10000), (true, 200000) })
                {
                    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var child = runtime.Spawn(async context =>
                    {
                        var policy = new MapTerm(new Dictionary<Term, Term>
                        {
                            [Term.A("size")] = Term.I(size),
                            [Term.A("include_shared_binaries")] = Term.A(shared ? "true" : "false"),
                            [Term.A("error_logger")] = Term.A("false")
                        });
                        await runtime.Modules.Call(
                            context,
                            "erlang",
                            "process_flag",
                            Term.A("max_heap_size"),
                            policy
                        );
                        if (mode != "hold")
                            await runtime.Modules.Call(
                                context,
                                "erlang",
                                "process_flag",
                                Term.A("message_queue_data"),
                                Term.A(mode)
                            );
                        ready.SetResult();
                        var message = await context.ReceiveAsync(
                            term => mode == "hold" || term.Equals(Term.A("ready")) ? term : null,
                            ProcessInfoDefaultSubsetHostNames.Deadline) ?? throw new TimeoutException();
                        if (mode == "hold")
                            await runtime.Modules.Call(
                                context,
                                "erlang",
                                "put",
                                Term.A("hold"),
                                message
                            );
                        await runtime.Modules.Call(context, "erlang", "garbage_collect");
                        var info = (TupleTerm)await runtime.Modules.Call(
                            context,
                            "erlang",
                            "process_info",
                            context.Self,
                            Term.A("binary")
                        );
                        var rows = Cons.Items(info.Items[1]).Cast<TupleTerm>().ToArray();
                        if (rows.Length != (mode == "off_heap" ? 0 : headers)
                            || rows.Any(row => !row.Items[1].Equals(Term.I(1048576))))
                            throw new InvalidOperationException($"Unexpected binary references in {mode}");
                        if (mode != "hold")
                        {
                            var heap = (TupleTerm)await runtime.Modules.Call(
                                context,
                                "erlang",
                                "process_info",
                                context.Self,
                                Term.A("heap_size")
                            );
                            var total = (TupleTerm)await runtime.Modules.Call(
                                context,
                                "erlang",
                                "process_info",
                                context.Self,
                                Term.A("total_heap_size")
                            );
                            if (!heap.Items[1].Equals(total.Items[1]))
                                throw new InvalidOperationException($"Duplicate fragment charge in {mode}");
                        }

                        return Nil.Value;
                    });
                    await ready.Task.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
                    runtime.Send(child.Pid, Term.Tuple(Term.A("setup"), value));
                    if (mode != "hold") runtime.Send(child.Pid, Term.A("ready"));
                    var result = await child.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
                    bool killed = mode != "off_heap" && shared && headers * (1048576 / IntPtr.Size) > size;
                    if (!result.Equals(Term.A(killed ? "killed" : ProcessExitReasons.Normal)))
                        throw new InvalidOperationException($"Mode={mode}, BinRefs={headers}, shared={shared}, size={size}, exit={result}");
                }
            }
    }

    private static async Task CheckMajorBoundary()
    {
        await using var runtime = new ProcessRuntime(1);
        var setup = runtime.Spawn(async context =>
            await runtime.Modules.Call(
                context,
                "erlang",
                "system_flag",
                Term.A("min_heap_size"),
                Term.I(4096)
            ));
        if (!(await setup.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline)).Equals(Term.A("normal")))
            throw new InvalidOperationException("Could not set minimum heap size.");
        // The 4096 request rounds to 4185. The source and destination
        // require 8370 words together. Equality must not terminate the actor.
        foreach (int size in new[] { 8369, 8370, 8371 })
        {
            var child = runtime.Spawn(async context =>
            {
                var policy = new MapTerm(new Dictionary<Term, Term>
                {
                    [Term.A("size")] = Term.I(size),
                    [Term.A("error_logger")] = Term.A("false")
                });
                await runtime.Modules.Call(
                    context,
                    "erlang",
                    "process_flag",
                    Term.A("max_heap_size"),
                    policy
                );
                await runtime.Modules.Call(context, "erlang", "garbage_collect");

                return Nil.Value;
            });
            var reason = await child.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
            if (!reason.Equals(Term.A(size < 8370 ? "killed" : "normal")))
                throw new InvalidOperationException($"Major GC limit={size}, exit={reason}");
        }
    }
}
