using System.Reflection;
using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

// Actual ACK lifecycle integration plus the original native leaf race controls.
internal static class SuspensionRootLeaseChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task ReserveCommitCancel()
    {
        foreach (bool enabled in new[] { false, true })
        {
            await SuspensionAckAsyncChecks.Run(enabled);
            await SuspensionAckArgumentChecks.Run(enabled);
            await SuspensionAckCaptureChecks.Run(enabled);
            await One(enabled);
            await ForeignPayload(enabled);
            await CommitDisposeRace(enabled);
        }
    }

    private static async Task One(bool enabled)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(enabled);
        var provider = Provider(runtime);
        object domain = Property(runtime, Domain);
        object baseline = Call(domain, SuspensionRootLeaseNames.Snapshot)!;
        int destroyed = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref destroyed);
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        nint pointer = (nint)Property(payload, SuspensionRootLeaseNames.Pointer);
        Marshal.WriteByte(pointer, 0, SuspensionRootLeaseNames.Sentinel);
        BitString binary = Binary(runtime, payload);
        object first = Call(payload, SuspensionRootLeaseNames.Reserve)!;
        object cancelled = Call(payload, SuspensionRootLeaseNames.Reserve)!;
        object staleReservation = Call(payload, SuspensionRootLeaseNames.Reserve)!;
        Task? imageRetirement = null;
        bool nativeReleased = false;
        try
        {
            using ((IDisposable)Call(payload, SuspensionRootLeaseNames.NormalRetain)!)
                Check(PhysicalReferences(payload) == 2 && destroyed == 0);
            Check(PhysicalReferences(payload) == 1 && destroyed == 0);
            ((IDisposable)cancelled).Dispose();
            Check(PhysicalReferences(payload) == 1);
            bool rejected = false;
            try
            {
                Call(payload, SuspensionRootLeaseNames.Admit, cancelled);
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            Check(rejected && PhysicalReferences(payload) == 1);
            Call(payload, SuspensionRootLeaseNames.Admit, first);
            Check(PhysicalReferences(payload) == 2 && binary.ToArray()[0] == SuspensionRootLeaseNames.Sentinel);
            bool repeated = false;
            try
            {
                Call(payload, SuspensionRootLeaseNames.Admit, first);
            }
            catch (InvalidOperationException)
            {
                repeated = true;
            }
            Check(repeated && PhysicalReferences(payload) == 2);
            Call(payload, SuspensionRootLeaseNames.ReleaseNative);
            nativeReleased = true;
            Check(PhysicalReferences(payload) == 1 && destroyed == 0);
            imageRetirement = (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
            Check(!imageRetirement.IsCompleted && !provider.Owner.Disposed);
            Check(binary.ToArray()[0] == SuspensionRootLeaseNames.Sentinel);
            Call(first, SuspensionRootLeaseNames.DisposeGuest);
            await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
            await imageRetirement.WaitAsync(Deadline);
            Check(destroyed == 1 && provider.Owner.Disposed);
            object final = Call(domain, SuspensionRootLeaseNames.Snapshot)!;
            Check((long)Property(final, SuspensionRootLeaseNames.Created) == (long)Property(baseline, SuspensionRootLeaseNames.Created) + 1);
            Check((long)Property(final, SuspensionRootLeaseNames.Reclaimed) == (long)Property(baseline, SuspensionRootLeaseNames.Reclaimed) + 1);
            Check((long)Property(final, SuspensionRootLeaseNames.NativeBytes) == (long)Property(baseline, SuspensionRootLeaseNames.NativeBytes));
            Check((int)Property(final, SuspensionRootLeaseNames.Live) == (int)Property(baseline, SuspensionRootLeaseNames.Live));
            Check((int)Property(final, SuspensionRootLeaseNames.Pending) == 0 && Property(final, SuspensionRootLeaseNames.Failure) is null);
            bool staleAdmission = false;
            try
            {
                Call(payload, SuspensionRootLeaseNames.Admit, staleReservation);
            }
            catch (ObjectDisposedException)
            {
                staleAdmission = true;
            }
            Check(staleAdmission);
            ((IDisposable)staleReservation).Dispose();
            bool stale = false;
            try
            {
                _ = binary.ToArray();
            }
            catch (ObjectDisposedException)
            {
                stale = true;
            }
            Check(stale);
        }
        finally
        {
            ((IDisposable)cancelled).Dispose();
            ((IDisposable)staleReservation).Dispose();
            ((IDisposable)first).Dispose();
            if (!nativeReleased) Call(payload, SuspensionRootLeaseNames.ReleaseNative);
            await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
            imageRetirement ??= (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
            await imageRetirement.WaitAsync(Deadline);
            GC.KeepAlive(binary);
            GC.KeepAlive(destructor);
        }
    }

    private static async Task ForeignPayload(bool enabled)
    {
        await using var firstRuntime = OwnedGuestRuntimeFactory.Create(enabled);
        await using var secondRuntime = OwnedGuestRuntimeFactory.Create(enabled);
        var firstProvider = Provider(firstRuntime);
        var secondProvider = Provider(secondRuntime);
        int destroyed = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref destroyed);
        object firstPayload = Allocate(firstRuntime, firstProvider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        object secondPayload = Allocate(secondRuntime, secondProvider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        object lease = Call(firstPayload, SuspensionRootLeaseNames.Reserve)!;
        try
        {
            bool rejected = false;
            try
            {
                Call(secondPayload, SuspensionRootLeaseNames.Admit, lease);
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            Check(rejected && PhysicalReferences(firstPayload) == 1 && PhysicalReferences(secondPayload) == 1 && destroyed == 0);
        }
        finally
        {
            ((IDisposable)lease).Dispose();
            Call(firstPayload, SuspensionRootLeaseNames.ReleaseNative);
            Call(secondPayload, SuspensionRootLeaseNames.ReleaseNative);
            await Task.WhenAll(
                (Task)Property(firstPayload, SuspensionRootLeaseNames.Retired),
                (Task)Property(secondPayload, SuspensionRootLeaseNames.Retired)
            ).WaitAsync(Deadline);
            await Task.WhenAll(
                (Task)Call(firstProvider.Bindings, SuspensionRootLeaseNames.RetireImage)!,
                (Task)Call(secondProvider.Bindings, SuspensionRootLeaseNames.RetireImage)!
            ).WaitAsync(Deadline);
            GC.KeepAlive(destructor);
        }
        Check(destroyed == 2 && firstProvider.Owner.Disposed && secondProvider.Owner.Disposed);
    }

    private static async Task CommitDisposeRace(bool enabled)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(enabled);
        var provider = Provider(runtime);
        int destroyed = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref destroyed);
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        try
        {
            for (int index = 0; index < SuspensionRootLeaseNames.RaceAttempts; index++)
            {
                object lease = Call(payload, SuspensionRootLeaseNames.Reserve)!;
                var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Task commit = Task.Run(async () =>
                {
                    await start.Task;
                    try
                    {
                        Call(payload, SuspensionRootLeaseNames.Admit, lease);
                    }
                    catch (InvalidOperationException) { }
                });
                Task dispose = Task.Run(async () =>
                {
                    await start.Task;
                    ((IDisposable)lease).Dispose();
                });
                start.SetResult();
                try
                {
                    await Task.WhenAll(commit, dispose).WaitAsync(Deadline);
                }
                finally
                {
                    ((IDisposable)lease).Dispose();
                }
                Check(PhysicalReferences(payload) == 1 && destroyed == 0);
            }
        }
        finally
        {
            Call(payload, SuspensionRootLeaseNames.ReleaseNative);
            await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
            await ((Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!).WaitAsync(Deadline);
            GC.KeepAlive(destructor);
        }
        Check(destroyed == 1 && provider.Owner.Disposed);
    }

    private static long PhysicalReferences(object payload)
    {
        Type header = typeof(ProcessRuntime).Assembly.GetType(SuspensionRootLeaseNames.Header, true)!;
        nint allocation = (nint)payload.GetType().GetField(SuspensionRootLeaseNames.Allocation, Members)!.GetValue(payload)!;
        int offset = checked((int)Marshal.OffsetOf(header, SuspensionRootLeaseNames.RefCount));

        return Marshal.ReadInt64(allocation, offset);
    }
}
