using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;
using static Erlang.Tests.NativeResourceUpgradeNames;

namespace Erlang.Tests;

internal static class NativeResourceUpgradeChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task PreadmittedAcrossDomainClose()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        object domain = Property(runtime, Domain);
        object table = NativeResourceMagicAccess.Table(runtime);
        var first = NativeResourceMagicAccess.Pending(runtime);
        using var firstLoad = (IDisposable)NativeResourceMagicAccess.Begin(runtime, first);
        int oldCalls = 0, newCalls = 0;
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Destructor oldDestructor = (_, _) => Interlocked.Increment(ref oldCalls);
        Destructor newDestructor = (_, _) =>
        {
            entered.TrySetResult();
            release.Wait();
            Interlocked.Increment(ref newCalls);
        };
        var original = NativeResourceMagicAccess.Open(
            firstLoad,
            NativeResourceUpgradeNames.TypeName,
            Create,
            Marshal.GetFunctionPointerForDelegate(oldDestructor)
        );
        NativeResourceLifetimeAccess.Check(original.Type is not null);
        NativeResourceMagicAccess.Publish(firstLoad, first);
        object payload = Call(
            domain,
            AllocateMethod,
            original.Type!,
            (nuint)PayloadBytes
        )!;
        NativeResourcePendingImage? next = null;
        IDisposable? nextLoad = null;
        bool released = false, published = false;
        try
        {
            next = NativeResourceMagicAccess.Pending(runtime);
            nextLoad = (IDisposable)NativeResourceMagicAccess.Begin(runtime, next);
            // Admission is before the simulated callback opens; only the real
            // operation token survives close, not a second closing validation.
            object authority = Call(nextLoad, Prepare)!;
            var before = NativeResourceMagicAccess.Open(
                nextLoad,
                BeforeTypeName,
                Create,
                Marshal.GetFunctionPointerForDelegate(newDestructor)
            );
            NativeResourceLifetimeAccess.Check(before.Type is not null && before.Tried == Create);
            Task close = (Task)Call(domain, BeginClose)!;
            NativeResourceLifetimeAccess.Check(!close.IsCompleted && !next.Owner.Disposed);
            // These are native callback opens AFTER actual domain/table close.
            // They require this exact operation's pre-admitted snapshot/custody;
            // ordinary generic lookup/create must remain closed to new loads.
            var replacement = NativeResourceMagicAccess.Open(
                nextLoad,
                NativeResourceUpgradeNames.TypeName,
                Takeover,
                Marshal.GetFunctionPointerForDelegate(newDestructor)
            );
            var empty = NativeResourceMagicAccess.Open(
                nextLoad,
                EmptyTypeName,
                Create,
                Marshal.GetFunctionPointerForDelegate(newDestructor)
            );
            NativeResourceLifetimeAccess.Check(ReferenceEquals(original.Type, replacement.Type) && replacement.Tried == Takeover);
            NativeResourceLifetimeAccess.Check(empty.Type is not null && empty.Tried == Create);
            using (var publication = (IDisposable)Call(authority, Acquire)!)
            {
                PublishOwner(next);
                published = true;
                Call(publication, Commit, true);
                CheckNoNames(table, first.Image);
                CheckNoNames(table, next.Image);
            }
            // Empty callback-bearing type must retire its own actual version pin;
            // the live payload keeps only the taken-over callback image alive.
            Task oldRetirement = (Task)Call(first.Bindings, Retire)!;
            await oldRetirement.WaitAsync(Deadline);
            NativeResourceLifetimeAccess.Check(first.Owner.Disposed && oldCalls == 0 && newCalls == 0);
            Task newRetirement = (Task)Call(next.Bindings, Retire)!;
            NativeResourceLifetimeAccess.Check(!newRetirement.IsCompleted && !next.Owner.Disposed && !close.IsCompleted);
            Call(payload, Release);
            released = true;
            await entered.Task.WaitAsync(Deadline);
            NativeResourceLifetimeAccess.Check(oldCalls == 0 && newCalls == 0 && !next.Owner.Disposed
                && !newRetirement.IsCompleted && !close.IsCompleted);
            release.Set();
            await ((Task)Property(payload, Retired)).WaitAsync(Deadline);
            await newRetirement.WaitAsync(Deadline);
            await close.WaitAsync(Deadline);
            NativeResourceLifetimeAccess.Check(next.Owner.Disposed && oldCalls == 0 && newCalls == 1);
            CheckDrained(domain);
        }
        finally
        {
            release.Set();
            if (!released) Call(payload, Release);
            nextLoad?.Dispose();
            if (next is not null && !published)
            {
                await next.Owner.DisposeAsync();
                ((IDisposable)next.Reservation).Dispose();
            }
            await ((Task)Property(payload, Retired)).WaitAsync(Deadline);
            await ((Task)Call(first.Bindings, Retire)!).WaitAsync(Deadline);
            if (next is not null)
                await ((Task)Call(next.Bindings, Retire)!).WaitAsync(Deadline);
            GC.KeepAlive(oldDestructor);
            GC.KeepAlive(newDestructor);
        }
    }

    internal static async Task CloseBeforeAdmissionRejected()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        object domain = Property(runtime, Domain);
        object table = NativeResourceMagicAccess.Table(runtime);
        var image = NativeResourceMagicAccess.Pending(runtime);
        using var transaction = (IDisposable)NativeResourceMagicAccess.Begin(runtime, image);
        bool rejected = false;
        try
        {
            var opened = NativeResourceMagicAccess.Open(transaction, EmptyTypeName, Create);
            NativeResourceLifetimeAccess.Check(opened.Type is not null);
            Task close = (Task)Call(domain, BeginClose)!;
            NativeResourceLifetimeAccess.Check(!close.IsCompleted);
            try
            {
                Call(transaction, Prepare);
            }
            catch (ObjectDisposedException)
            {
                rejected = true;
            }
            NativeResourceLifetimeAccess.Check(rejected && !close.IsCompleted);
            transaction.Dispose();
            await image.Owner.DisposeAsync();
            ((IDisposable)image.Reservation).Dispose();
            await ((Task)Call(image.Bindings, Retire)!).WaitAsync(Deadline);
            await close.WaitAsync(Deadline);
            CheckNoNames(table, image.Image);
            CheckDrained(domain);
        }
        finally
        {
            transaction.Dispose();
            await image.Owner.DisposeAsync();
            ((IDisposable)image.Reservation).Dispose();
        }
    }

    private static void PublishOwner(NativeResourcePendingImage image)
        => Call(
            image.Bindings,
            Publish,
            image.Reservation,
            System.Array.Empty<KeyValuePair<(string Name, int Arity), ErlangFunction>>(),
            image.Owner
        );

    private static void CheckNoNames(object table, object image)
    {
        Call(table, EnterNames);
        try
        {
            NativeResourceLifetimeAccess.Check(((System.Array)Call(table, Nodes, image)!).Length == 0);
        }
        finally
        {
            Call(table, LeaveNames);
        }
    }

    private static void CheckDrained(object domain)
    {
        object snapshot = Call(domain, Snapshot)!;
        NativeResourceLifetimeAccess.Check((long)Property(snapshot, LiveBytes) == 0 && (int)Property(snapshot, LiveResources) == 0
            && (int)Property(snapshot, Pending) == 0 && (bool)Property(snapshot, Joined)
            && (bool)Property(snapshot, Succeeded) && Property(snapshot, Failure) is null);
    }
}
