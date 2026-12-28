using System.Numerics;
using static Erlang.Tests.ListIntegerFragmentNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static class ListIntegerFragmentChecks
{
    private static void Check(bool valid)
    {
        if (!valid)
            throw new InvalidOperationException(Failure);
    }

    internal static async Task Lifetime()
    {
        var modules = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Guard.ErlangModule),
            RuntimeModuleSelection.Managed(Collector.Module),
            RuntimeModuleSelection.Managed(Guard.ListsModule)
        ]);
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = true,
            DirtyCpuSchedulerCount = 1,
            DirtyIoSchedulerCount = 1
        };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules, options, CancellationToken.None);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task Collect()
            {
                var result = await runtime.Modules.Call(context, Guard.ErlangModule, Collector.Function);
                Check(result.Equals(Term.A(Collector.True)));
            }

            await Collect();
            var heap = Property(context, Collector.Heap);
            using var frame = (IDisposable)Call(heap, Collector.Enter)!;

            int Slot() => (int)Call(frame, Collector.Reserve)!;

            long Capacity() => (long)Property(heap, Fragments);

            Integer Number(int slot, BigInteger value) => (Integer)Call(
                frame,
                Allocate,
                slot,
                value
            )!;

            object Storage(Integer value) => Property(value, ListSequenceNames.OwnedInteger);

            int first = Slot(), alias = Slot(), ordinary = Slot();
            var magnitude = BigInteger.One << ListSequenceNames.Magnitude;
            var small = Number(first, BigInteger.One);
            Check(small.Value.IsOne && Storage(small) is null && Capacity() == 0);

            // The ordinary graph-adoption route retains its original placement.
            var original = (Integer)Call(
                frame,
                Adopt,
                ordinary,
                new Integer(magnitude)
            )!;
            Check(!(bool)Property(Property(Storage(original), Block), Fragment) && Capacity() == 0);
            long young = (long)Property(heap, Young);
            var positive = Number(first, magnitude);
            var payload = Storage(positive);
            var slab = Property(payload, Block);
            int words = (int)Property(payload, Words);
            Check(ReferenceEquals(heap, Property(payload, Owner)) && (bool)Property(slab, Fragment));
            Check(words == 1 + ListSequenceNames.Magnitude / (IntPtr.Size * 8) + 1);
            Check(Capacity() == words && (long)Property(heap, Young) == young);
            Check(ReferenceEquals(positive, Call(
                frame,
                Alias,
                alias,
                positive
            )));

            // A rejected operand cannot publish into the existing root or
            // reserve an unaccounted fragment.
            try
            {
                Number(first, BigInteger.One << (DigitLimit * IntPtr.Size * 8));
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException failure)
            {
                Check(failure.Reason.Equals(Term.A(SystemLimit)));
            }
            Check(ReferenceEquals(positive, Call(frame, Collector.Read, first)) && Capacity() == words);
            var negative = Number(first, -magnitude);
            var other = Storage(negative);
            Check(Capacity() == words * 2 && !ReferenceEquals(Property(other, Block), slab));
            using (var borrow = (IDisposable)Call(
                heap,
                Borrow,
                frame,
                positive
            )!)
            {
                await Collect();
                Check(positive.Value == magnitude && negative.Value == -magnitude);
                Check(ReferenceEquals(Property(payload, Block), slab) && Capacity() >= words);
                Check(ReferenceEquals(positive, Call(frame, Collector.Read, alias)));
            }
            await Collect();
            Check(!ReferenceEquals(Property(payload, Block), slab));
            Check(!(bool)Property(Property(other, Block), Fragment) && Capacity() == 0);
            Check(positive.Value == magnitude && negative.Value == -magnitude);
            Call(frame, Collector.Clear, alias);
            await Collect();
            Refused(() => _ = positive.Value);
            Check(negative.Value == -magnitude && original.Value == magnitude);
            Call(frame, Collector.Clear, first);
            await Collect();
            Refused(() => _ = negative.Value);
            await Division(heap, frame, Collect);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Division(object heap, object frame, Func<Task> collect)
    {
        int slot = (int)Call(frame, Collector.Reserve)!;

        long Capacity() => (long)Property(heap, Fragments);

        Integer Result(Integer left, Integer right, bool remainder)
            => (Integer)Call(
                frame,
                Divide,
                slot,
                left,
                right,
                remainder
            )!;

        var divisor = new Integer(BigInteger.One << ListSequenceNames.Magnitude);
        var tail = BigInteger.One << TailBit;
        var dividend = new Integer(divisor.Value + tail);
        // A one-digit quotient reservation plus its header precedes the
        // retained remainder. The actual quotient is an immediate.
        var remainder = Result(dividend, divisor, true);
        var payload = Property(remainder, ListSequenceNames.OwnedInteger);
        int words = (int)Property(payload, Words);
        Check(remainder.Value == tail && (int)Property(payload, Offset) == 2 && Capacity() == 2 + words);
        Check(ReferenceEquals(remainder, Result(remainder, divisor, true)));
        try
        {
            Result(dividend, new Integer(0), false);
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Check(error.Reason.Equals(Term.A(BadArithmetic)));
        }
        Check(ReferenceEquals(remainder, Call(frame, Collector.Read, slot)));
        await collect();
        Check(remainder.Value == tail && Capacity() == 0);
        var quotient = Result(dividend, divisor, false);
        Check(quotient.Value.IsOne && Capacity() == 2 + words);
        await collect();
        Check(Capacity() == 0);
        Refused(() => _ = remainder.Value);

        // Both normalized outputs are boxed and occupy the same physical
        // fragment. The dead sibling disappears on the next collection.
        var larger = new Integer(-((divisor.Value * divisor.Value) + tail));
        var negative = Result(larger, divisor, true);
        var other = Property(negative, ListSequenceNames.OwnedInteger);
        Check(negative.Value == -tail && (int)Property(other, Offset) > 0);
        Check(Capacity() == (int)Property(other, Offset) + words);
        await collect();
        Check(negative.Value == -tail && Capacity() == 0);
        var bigQuotient = Result(larger, divisor, false);
        Check(bigQuotient.Value == -divisor.Value && Capacity() > words);
        Call(frame, Collector.Clear, slot);
        await collect();
        Refused(() => _ = negative.Value);
        Refused(() => _ = bigQuotient.Value);
        Check(Capacity() == 0);
    }
}
