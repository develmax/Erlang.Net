using static Erlang.Tests.AllocatorGatherHostAccess;
using Names = Erlang.Tests.NativeBlockTestNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    internal static async Task ShrinkCells()
    {
        await using var runtime = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        object source = Get(runtime, Names.HeapStorage);
        // Keep the physical owner isolated from any incidental bootstrap heaps.
        object arena = Activator.CreateInstance(
            source.GetType(),
            Flags,
            null,
            new object[] { AllocatorBackendNames.ProcessHeap },
            null
        )!;
        Type buffer = typeof(ProcessRuntime).Assembly.GetType(Names.BufferType, true)!;
        int words = AllocatorControlTestNames.SampleLength / IntPtr.Size;
        var values = new Term[] { Term.Tuple(Term.I(Names.Marker)), Term.I(-Names.Marker) };

        IDisposable CreateBuffer(int size) => (IDisposable)Activator.CreateInstance(
            buffer,
            Flags,
            null,
            new object[] { size, arena, AllocatorGatherNames.HeapType },
            null
        )!;

        object[] Spans() => ((Array)Call(arena, Names.Capture)!).Cast<object>().OrderBy(row => (int)Get(row, Names.BlockOffset)).ToArray();

        foreach (bool shared in new[] { false, true })
        {
            if (shared) Call(arena, Names.Activate, (ulong)Names.Threshold);
            using (var first = CreateBuffer(words))
            using (var next = CreateBuffer(words))
            {
                Call(
                    first,
                    Names.WriteTerms,
                    values,
                    0
                );
                Call(
                    next,
                    Names.WriteTerms,
                    values,
                    words - values.Length
                );
                var entries = Spans();
                Require(entries.Length == 2 && (int)Get(arena, Names.Live) == (shared ? 1 : 0));
                if (shared)
                    Require(ReferenceEquals(Get(entries[0], Names.Placement), Get(entries[1], Names.Placement)));
                Require(!(bool)Call(
                    first,
                    Names.Shrink,
                    values.Length - 1,
                    words / 2,
                    true
                )!);
                Require(!(bool)Call(
                    next,
                    Names.Shrink,
                    values.Length,
                    words / 2,
                    true
                )!);
                Require((bool)Call(
                    first,
                    Names.Shrink,
                    values.Length,
                    words / 2,
                    true
                )!);
                var after = Spans();
                Require(after.Length == 2);
                foreach (object span in after)
                {
                    bool reduced = (ulong)Get(span, Names.Span) == (ulong)(words / 2 * IntPtr.Size);
                    Require((string)Get(span, Names.Kind) == (reduced ? AllocatorGatherNames.OldHeapType : AllocatorGatherNames.HeapType));
                }
                Require(after.Select(row => (ulong)Get(row, Names.Span)).Order().SequenceEqual(
                    new[] { (ulong)(words / 2 * IntPtr.Size), (ulong)(words * IntPtr.Size) }
                ));
                if (shared)
                {
                    Require((int)Get(after[0], Names.BlockOffset) == 0);
                    Require((int)Get(after[1], Names.BlockOffset) == words * IntPtr.Size);
                }
                for (int i = 0; i < values.Length; i++)
                {
                    Require(ReferenceEquals(Call(first, Names.ReadTerm, i), values[i]));
                    Require(ReferenceEquals(Call(next, Names.ReadTerm, words - values.Length + i), values[i]));
                }
                first.Dispose();
                Require(Spans().Length == 1);
                Require(ReferenceEquals(Call(next, Names.ReadTerm, words - 1), values[^1]));
            }
            Require(Spans().Length == 0 && (int)Get(arena, Names.Live) == 0);
        }
        runtime.AssertManagedOnly();
    }
}
