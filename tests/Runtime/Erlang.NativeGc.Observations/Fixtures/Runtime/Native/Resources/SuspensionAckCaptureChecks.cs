using System.Reflection;
using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

// Real transition tests. No queue flags, synthetic native payload, or runtime
// admission bypass is installed. The exact pinned BCL normal-return proof
// is separate from these exercised partial-admission and drain transitions.
internal static class SuspensionAckCaptureChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task Run(bool owned)
    {
        ThreadPoolReturnProofChecks.Run();

        await One(owned, partialAdmission: true);
        await One(owned, partialAdmission: false);
    }

    private static async Task One(bool owned, bool partialAdmission)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
        var provider = Provider(runtime);
        int destroyed = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref destroyed);
        object first = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        object? second = null;
        object? tag = null;
        Task? image = null;
        bool firstReleased = false, secondReleased = false;
        try
        {
            second = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
            Marshal.WriteByte((nint)Property(first, SuspensionRootLeaseNames.Pointer), 0, SuspensionAckCaptureNames.First);
            Marshal.WriteByte((nint)Property(second, SuspensionRootLeaseNames.Pointer), 0, SuspensionAckCaptureNames.Second);
            BitString firstBinary = Binary(runtime, first), secondBinary = Binary(runtime, second);
            Term value = Term.Tuple(firstBinary, secondBinary);
            Type portableType = typeof(ProcessRuntime).Assembly.GetType(SuspensionAckCaptureNames.Portable, true)!;
            object portable = portableType.GetMethod(SuspensionAckCaptureNames.Capture,
                BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [value])!;
            object owner = Property(runtime, SuspensionAckCaptureNames.Roots);
            tag = Call(
                owner,
                SuspensionAckCaptureNames.Prepare,
                runtime,
                portable
            )!;
            Array reservations = (Array)Field(tag, SuspensionAckCaptureNames.Reservations);
            Check(reservations.Length == 2 && References(first) == 1 && References(second) == 1);
            object graph = Field(tag, SuspensionAckCaptureNames.Graph);
            object work = Property(graph, SuspensionAckCaptureNames.Work);
            Task completion = (Task)Property(Property(work, SuspensionAckCaptureNames.Completion), SuspensionAckCaptureNames.Task);

            if (partialAdmission)
            {
                // Dispose is the actual supported reservation cancellation
                // transition; Admit172 must fail AFTER admitting its first leaf.
                ((IDisposable)reservations.GetValue(1)!).Dispose();
                bool rejected = false;
                lock (Field(runtime, SuspensionAckCaptureNames.Gate))
                    try
                    {
                        Call(tag, SuspensionAckCaptureNames.Admit);
                    }
                    catch (InvalidOperationException)
                    {
                        rejected = true;
                    }
                object firstLease = reservations.GetValue(0)!;
                bool firstOwnsFirst = (bool)Call(firstLease, SuspensionAckCaptureNames.BelongsTo, first)!;
                Check(rejected && References(firstOwnsFirst ? first : second) == 2
                    && References(firstOwnsFirst ? second : first) == 1 && destroyed == 0);
                Check(firstBinary.ToArray()[0] == SuspensionAckCaptureNames.First
                    && secondBinary.ToArray()[0] == SuspensionAckCaptureNames.Second);
            }
            else
            {
                lock (Field(runtime, SuspensionAckCaptureNames.Gate)) Call(tag, SuspensionAckCaptureNames.Admit);
                Check(References(first) == 2 && References(second) == 2);
                // Close the REAL cleanup owner and await its actual ACK pump.
                // The still-owned graph prevents work completion at this point.
                Call(owner, SuspensionAckCaptureNames.Stop);
                Task pump = (Task)Field(owner, SuspensionAckCaptureNames.Pump);
                await pump.WaitAsync(Deadline);
                Check(!completion.IsCompleted);
                Task drain = (Task)Call(owner, SuspensionAckCaptureNames.Drain)!;
                Check(!drain.IsCompleted);
                Call(first, SuspensionRootLeaseNames.ReleaseNative);
                firstReleased = true;
                Call(second, SuspensionRootLeaseNames.ReleaseNative);
                secondReleased = true;
                image = (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
                Check(destroyed == 0 && !image.IsCompleted);
                Check(firstBinary.ToArray()[0] == SuspensionAckCaptureNames.First
                    && secondBinary.ToArray()[0] == SuspensionAckCaptureNames.Second);
                await ((IAsyncDisposable)tag).DisposeAsync();
                await drain.WaitAsync(Deadline);
            }
            if (!firstReleased)
            {
                Call(first, SuspensionRootLeaseNames.ReleaseNative);
                firstReleased = true;
            }
            if (!secondReleased)
            {
                Call(second, SuspensionRootLeaseNames.ReleaseNative);
                secondReleased = true;
            }
            image ??= (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
            await ((IAsyncDisposable)tag).DisposeAsync();
            await completion.WaitAsync(Deadline);
            await Task.WhenAll(
                (Task)Property(first, SuspensionRootLeaseNames.Retired),
                (Task)Property(second, SuspensionRootLeaseNames.Retired),
                image
            ).WaitAsync(Deadline);
            Check(destroyed == 2 && provider.Owner.Disposed && Property(work, SuspensionAckCaptureNames.Failure) is null);
            GC.KeepAlive(value);
        }
        finally
        {
            if (tag is not null) await ((IAsyncDisposable)tag).DisposeAsync();
            if (!firstReleased) Call(first, SuspensionRootLeaseNames.ReleaseNative);
            if (second is not null && !secondReleased) Call(second, SuspensionRootLeaseNames.ReleaseNative);
            await runtime.DisposeAsync();
            await ((Task)Property(first, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
            if (second is not null) await ((Task)Property(second, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
            image ??= (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
            await image.WaitAsync(Deadline);
            GC.KeepAlive(destructor);
        }
    }

    private static object Field(object value, string name)
        => value.GetType().GetField(name, Members)!.GetValue(value)!;

    private static long References(object payload)
    {
        Type header = typeof(ProcessRuntime).Assembly.GetType(SuspensionRootLeaseNames.Header, true)!;
        nint allocation = (nint)Field(payload, SuspensionRootLeaseNames.Allocation);
        int offset = checked((int)Marshal.OffsetOf(header, SuspensionRootLeaseNames.RefCount));

        return Marshal.ReadInt64(allocation, offset);
    }
}
