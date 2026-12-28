using static Erlang.Tests.AllocatorGatherHostAccess;
using HeapNames = Erlang.Tests.AllocatorFirstFitNames;
using Names = Erlang.Tests.NativeBlockTestNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    internal static async Task Heap()
    {
        const string name = AllocatorBackendNames.ProcessHeap;
        const int limit = AllocatorControlTestNames.SampleLength;
        int words = limit / IntPtr.Size;
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object arena = Get(runtime, Names.HeapStorage);
        object heap = Activator.CreateInstance(
            typeof(ProcessRuntime).Assembly.GetType(HeapNames.HeapName, true)!,
            Flags,
            null,
            new object[] { runtime },
            null
        )!;

        object[] Find(string type, int bytes) =>
            ((Array)Call(arena, Names.Capture)!).Cast<object>()
                .Where(entry => (string)Get(entry, Names.Kind) == type && (ulong)Get(entry, Names.Span) == (ulong)bytes)
                .ToArray();

        object? Placement(string type, int bytes)
        {
            object entry = Find(type, bytes).Single();

            return entry.GetType().GetProperty(Names.Placement, Flags)!.GetValue(entry);
        }

        object Fragment(int length) => Call(
            heap,
            Names.Fragments,
            (long)length,
            0L
        )!;

        try
        {
            using var frame = (IDisposable)Call(heap, HeapNames.Enter)!;
            int slot = (int)Call(frame, HeapNames.Reserve)!;
            Term input = Term.Tuple(Term.I(Names.Marker), Term.I(-Names.Marker));
            Call(
                frame,
                Names.Set,
                slot,
                input
            );
            var value = (TupleTerm)Call(frame, Names.Read, slot)!;
            object sequence = Get(value, HeapNames.Storage);

            object CurrentBuffer() => Get(Get(sequence, HeapNames.Slab), Names.Buffer);

            nint Address() => (nint)Call(
                CurrentBuffer(),
                Names.HeaderAddress,
                (int)Get(sequence, HeapNames.Offset),
                HeapNames.TupleHeaderWords
            )!;

            object original = CurrentBuffer();
            nint before = Address();
            object early = Fragment(words - 2);
            await Configure(
                actor,
                runtime,
                name,
                limit
            );
            object dedicated = Fragment(words);
            object larger = Fragment(words + 1);
            Require(Placement(AllocatorGatherNames.FragmentType, limit - 2 * IntPtr.Size) is null);
            Require(Placement(AllocatorGatherNames.FragmentType, limit) is null);
            Require(Placement(AllocatorGatherNames.FragmentType, limit + IntPtr.Size) is null);
            await Configure(
                actor,
                runtime,
                name,
                limit + 2 * IntPtr.Size
            );
            object equal = Fragment(words + 2);
            Require(Placement(AllocatorGatherNames.FragmentType, limit + 2 * IntPtr.Size) is null);
            object smaller = Fragment(words - 1);
            Require(Placement(AllocatorGatherNames.FragmentType, limit - IntPtr.Size) is not null);
            Require(Placement(AllocatorGatherNames.FragmentType, limit) is null);
            Require(Extents(await Query(
                actor,
                runtime,
                name,
                true
            )).Contains((ulong)limit));

            // A rejected copy peak leaves the address untouched. The next
            // minor collection promotes this same sequence into pooled old
            // space and releases each unreferenced fragment exactly once.
            Call(
                heap,
                Names.Limited,
                false,
                ushort.MaxValue,
                0UL,
                0UL
            );
            Require(ReferenceEquals(original, CurrentBuffer()) && before == Address());
            foreach (object slab in new[] { early, dedicated, larger, equal, smaller })
                Require((bool)Get(Get(slab, Names.Buffer), Names.Disposed));
            Call(
                heap,
                Names.Promote,
                false,
                ushort.MaxValue,
                (ulong)(words - 1)
            );
            Require(!ReferenceEquals(original, CurrentBuffer()) && before != Address());
            Require((bool)Get(original, Names.Disposed));
            Require(Placement(AllocatorGatherNames.OldHeapType, limit - IntPtr.Size) is not null);
            Require(ReferenceEquals(sequence, Get(value, HeapNames.Storage)) && value.Equals(input));

            object promoted = CurrentBuffer();
            Call(
                heap,
                HeapNames.Collect,
                true,
                ushort.MaxValue
            );
            Require((bool)Get(promoted, Names.Disposed));
            Require(ReferenceEquals(sequence, Get(value, HeapNames.Storage)) && value.Equals(input));
        }
        finally
        {
            await (Task)Call(heap, HeapNames.Retire)!;
        }
        Require(Find(AllocatorGatherNames.OldHeapType, limit - IntPtr.Size).Length == 0);
        Require(Find(AllocatorGatherNames.FragmentType, limit).Length == 0);
    }
}
