using static Erlang.Tests.NativeResourceLifetimeAccess;

namespace Erlang.Tests;

internal static class MagicHeapLimitChecks
{
    internal static async Task Run(ProcessRuntime runtime, ReferenceTerm reference, ulong words)
    {
        // Each fixture owns its runtime. Match the reference min_heap_size
        // and apply the same rounded minimum to all three new actors.
        Call(
            runtime,
            "ChangeHeapDefault",
            Term.A("min_heap_size"),
            Term.I(4096)
        );
        foreach (var (shared, limit) in new[] { (false, 10000), (true, 10000), (true, 1000000) })
        {
            var child = runtime.Spawn(async context =>
            {
                var policy = new MapTerm(new Dictionary<Term, Term>
                {
                    [Term.A("size")] = Term.I(limit),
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
                var heap = Property(context, "TermHeap506");
                using var frame = (IDisposable)Call(heap, "Enter")!;
                Call(
                    frame,
                    "Set",
                    (int)Call(frame, "Reserve")!,
                    reference
                );
                NativeResourceLifetimeAccess.Check((ulong)Property(heap, "BinaryPressureWords") == words);
                await runtime.Modules.Call(context, "erlang", "garbage_collect");
                NativeResourceLifetimeAccess.Check((ulong)Call(heap, "SharedBinaryWords")! == words);
                var info = await runtime.Modules.Call(
                    context,
                    "erlang",
                    "process_info",
                    context.Self,
                    Term.A("binary")
                );
                NativeResourceLifetimeAccess.Check(info.Equals(Term.Tuple(Term.A("binary"), Nil.Value)));

                return Nil.Value;
            });
            var reason = await child.Completion.WaitAsync(TimeSpan.FromSeconds(15));
            bool killed = 8370UL + (shared ? words : 0UL) > (ulong)limit;
            if (!reason.Equals(Term.A(killed ? "killed" : "normal")))
                throw new InvalidOperationException($"Magic words={words}, shared={shared}, limit={limit}, exit={reason}");
        }
    }
}
