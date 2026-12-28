using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.ResourceBinaryTestNames;
using static Erlang.Tests.BinaryMoveNames;
using Blocks = Erlang.Tests.NativeBlockTestNames;
using Budget = Erlang.Tests.ProcLibHibernateLimitNames;
using Arena = Erlang.Tests.ProcLibSleepHeapNames;

namespace Erlang.Tests;

internal static partial class BinaryMoveChecks
{
    private static bool HibernateSweep(object heap)
    {
        Call(
            heap,
            Budget.Collect,
            true,
            ushort.MaxValue,
            0UL,
            233UL,
            (0UL, 0, true)
        );

        return (bool)Call(heap, ReadonlyCompact)!;
    }

    internal static async Task Hibernate()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        foreach (string control in new[] { Shift, Alias, Borrow, PinHeader, PinView })
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            try
            {
                await actor.InvokeAsync(async context =>
                {
                    await HibernatingAliases(context, control);

                    return true;
                });
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"{BinaryMoveNames.Failure} {control}", error);
            }
        }
    }

    private static async Task HibernatingAliases(ProcessContext context, string control)
    {
        object heap = Property(context, Heap);
        using var roots = (IDisposable)Call(heap, Enter)!;
        var prefix = Root(roots, new BitString(new byte[1024]));
        var bytes = Enumerable.Range(0, 512).Select(i => (byte)i).ToArray();
        var first = Root(roots, new BitString(bytes));
        // A view without an origin recipe must acquire its own BinRef even
        // though an existing frame keeps the same native backing alive.
        var second = Root(roots, (BitString)Call(first.Value, Detach)!);
        var one = Read(heap, first.Value);
        var two = Read(heap, second.Value);
        Check(one.Address != two.Address && one.Data == two.Data && two.Next == one.Address);
        var original = Lookup(heap, first.Value);
        var owner = Property(original, Backing);
        var retirement = (Task)Property(owner, Retirement);
        Check(ReferenceEquals(owner, Property(Lookup(heap, second.Value), Backing)));
        int recipeSlot = -1, sliceSlot = -1;
        BitString? slice = null;
        if (control == Alias)
        {
            var recipe = first.Value.SliceBits(8, 800);
            recipeSlot = (int)Call(roots, Reserve)!;
            Call(
                roots,
                SetLocal,
                recipeSlot,
                recipe
            );
            (slice, sliceSlot) = Root(roots, recipe);
            Check(Read(heap, slice) == one);
        }
        Call(roots, Clear, prefix.Slot);
        using var borrow = control == Borrow ? (IDisposable)Call(
            heap,
            Borrow,
            roots,
            first.Value
        )! : null;
        object? capability = null;
        if (control is PinHeader or PinView)
            lock (Property(heap, Gate))
            {
                object block = control == PinHeader ? Property(original, NodeBlock) : Property(first.Value, Storage);
                capability = Call(
                    heap,
                    NativeRawAddressTestNames.Capture,
                    block,
                    0,
                    control == PinHeader ? 3 : 5
                );
            }
        bool permitted = control is Shift or Alias;
        bool shrunk = HibernateSweep(heap);
        Check(shrunk == permitted);
        ExpectRetired(prefix.Value);
        Check(!retirement.IsCompleted);
        Check((ulong)Call(heap, Charge)! == (ulong)(2 * bytes.Length / IntPtr.Size));
        int compact = control == Alias ? 26 : 21;

        long Capacity() => (long)Property(heap, Arena.Capacity);
        Check(Capacity() == (permitted ? compact : 233));
        var after = Read(heap, first.Value);
        var top = Read(heap, second.Value);
        Check(after.Data == one.Data && top.Data == one.Data && after.Next == 0 && top.Next == after.Address);
        if (!permitted)
        {
            Check(after.Address == one.Address && top.Address == two.Address);
            if (capability is not null)
                lock (Property(heap, Gate)) Check((nint)Property(capability, NativeRawAddressTestNames.Address) != 0);
            Check(first.Value.ToArray().SequenceEqual(bytes));

            return;
        }
        Check((bool)Call(heap, AllLive, false)!);
        if (slice is not null) Check(Read(heap, slice) == after);
        if (control == Shift)
        {
            Call(roots, Clear, second.Slot);
            Check(!(bool)Call(heap, AllLive, true)!);
            await Sweep(context);
            ExpectRetired(second.Value);
            Check(first.Value.ToArray().SequenceEqual(bytes));
        }
        else
        {
            // Force a genuinely nonmoving minor. The staged old destination
            // and compact source must fit together even for warning-only GC.
            Call(
                heap,
                Budget.Collect,
                false,
                ushort.MaxValue,
                51UL,
                1UL,
                (1UL, 0, false)
            );
            Check(Capacity() == compact);
            ulong copyPeak = (ulong)compact + 51;
            object storage = Property(heap, Blocks.SlabStorage);

            int PromotionBlocks() => ((Array)Call(storage, Blocks.Capture)!).Cast<object>()
                .Count(row => (string)Property(row, Blocks.Kind) == AllocatorGatherNames.OldHeapType &&
                    (ulong)Property(row, Blocks.Span) == 51UL * (ulong)IntPtr.Size);
            int before = PromotionBlocks();
            Call(
                heap,
                RestoreMinimum,
                copyPeak - 1,
                51UL,
                true,
                128UL
            );
            Check(Capacity() == compact && Read(heap, first.Value) == after);
            Call(
                heap,
                RestoreMinimum,
                copyPeak,
                51UL,
                false,
                128UL
            );
            Check(Capacity() == compact && Read(heap, first.Value) == after);
            Call(
                heap,
                RestoreMinimum,
                copyPeak,
                51UL,
                true,
                833026UL
            );
            Check(Capacity() == compact && Read(heap, first.Value) == after);
            Check(PromotionBlocks() == before);
            Call(
                heap,
                RestoreMinimum,
                copyPeak,
                51UL,
                true,
                128UL
            );
            Check(Capacity() == 284);
            Check(PromotionBlocks() == before + 1);
            var moved = Read(heap, first.Value);
            Check(moved.Address != after.Address && moved.Data == one.Data && moved.Next == 0);
            Check(Read(heap, second.Value).Next == moved.Address && Read(heap, slice!) == moved);
            Call(roots, Clear, recipeSlot);
            Call(roots, Clear, first.Slot);
            Call(roots, Clear, second.Slot);
            await Sweep(context);
            Check(!retirement.IsCompleted && slice!.ToArray().SequenceEqual(bytes.AsSpan(1, 100).ToArray()));
            Call(roots, Clear, sliceSlot);
        }
        if (control == Shift) Call(roots, Clear, first.Slot);
        await Sweep(context);
        await retirement.WaitAsync(Deadline);
        ExpectRetired(first.Value);
        if (slice is not null) ExpectRetired(slice);
    }
}
