using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceAllocationNames;

namespace Erlang.Tests;

internal static class NativeResourceAllocationChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    // Real native backing and actual slab cells; not an OTP/public-metrics proof.
    internal static async Task SeparateNativeBytesAndGuestCells()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext context = await actor.Ready;
        object heap = Property(context, Heap);
        object domain = Property(runtime, NativeResourceLifetimeNames.Domain);
        var provider = Provider(runtime);
        object initialDomain = Call(domain, DomainSnapshot)!;
        long initialBytes = Number(initialDomain, NativeBytes);
        long initialCount = Number(initialDomain, NativeCount);
        long initialNativeReclaimed = Number(initialDomain, NativeReclaimed);
        object initialCells = Property(heap, Allocation);
        int destroyed = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref destroyed);
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        long actualNativeBytes = Number(payload, AllocationBytes);
        IDisposable? frame = null;
        bool nativeReleased = false;
        var failures = new List<Exception>();
        try
        {
            NativeResourceLifetimeAccess.Check(actualNativeBytes > NativeResourceLifetimeNames.PayloadBytes);
            CheckDomain(domain, initialBytes + actualNativeBytes, initialCount + 1);
            NativeResourceLifetimeAccess.Check(Occupied(Property(heap, Allocation)) == Occupied(initialCells));
            BitString binary = Binary(runtime, payload);
            frame = (IDisposable)Call(heap, Enter)!;
            int binarySlot = (int)Call(frame, Reserve)!;
            Call(
                frame,
                Set,
                binarySlot,
                binary
            );
            // Resource bits now have actual BinRef/SubBits cells and readers.
            NativeResourceLifetimeAccess.Check(Occupied(Property(heap, Allocation)) == Occupied(initialCells) + ResourceBinaryAllocationWords);
            int tupleSlot = (int)Call(frame, Reserve)!;
            Call(
                frame,
                Set,
                tupleSlot,
                Term.Tuple(binary, binary)
            );
            NativeResourceLifetimeAccess.Check(Occupied(Property(heap, Allocation)) == Occupied(initialCells) + TupleAllocationWords + 3 * ResourceBinaryAllocationWords);
            // Two views/aliases retain one actual backing allocation.
            CheckDomain(domain, initialBytes + actualNativeBytes, initialCount + 1);
            Call(payload, ReleaseNative);
            nativeReleased = true;
            NativeResourceLifetimeAccess.Check(destroyed == 0);
            frame.Dispose();
            frame = null;
            NativeResourceLifetimeAccess.Check(destroyed == 0);
            Call(heap, Collect);
            await ((Task)Property(payload, Retired)).WaitAsync(NativeResourceLifetimeNames.Deadline);
            NativeResourceLifetimeAccess.Check(destroyed == 1);
            CheckDomain(domain, initialBytes, initialCount);
            NativeResourceLifetimeAccess.Check(Number(Call(domain, DomainSnapshot)!, NativeReclaimed) == initialNativeReclaimed + 1);
            object reclaimed = Property(heap, Allocation);
            NativeResourceLifetimeAccess.Check(Occupied(reclaimed) == Occupied(initialCells));
            NativeResourceLifetimeAccess.Check(Number(reclaimed, Reclaimed) == Number(initialCells, Reclaimed) + TupleAllocationWords + 3 * ResourceBinaryAllocationWords);
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            try
            {
                frame?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                if (!nativeReleased) Call(payload, ReleaseNative);
                Call(heap, Collect);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                await ((Task)Property(payload, Retired)).WaitAsync(NativeResourceLifetimeNames.Deadline);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                await ((Task)Call(provider.Bindings, RetireImage)!).WaitAsync(NativeResourceLifetimeNames.Deadline);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            GC.KeepAlive(destructor);
        }
        if (failures.Count != 0) throw new AggregateException(failures);
    }

    private static long Number(object value, string property) => Convert.ToInt64(Property(value, property));

    private static long Occupied(object snapshot)
        => checked(Number(snapshot, Nursery) + Number(snapshot, Survivor) + Number(snapshot, Old));

    private static void CheckDomain(object domain, long bytes, long count)
    {
        object snapshot = Call(domain, DomainSnapshot)!;
        NativeResourceLifetimeAccess.Check(Number(snapshot, NativeBytes) == bytes && Number(snapshot, NativeCount) == count);
    }
}
