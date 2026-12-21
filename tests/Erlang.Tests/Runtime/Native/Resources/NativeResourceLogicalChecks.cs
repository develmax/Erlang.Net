using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;
using static Erlang.Tests.NativeResourceLogicalNames;

namespace Erlang.Tests;

internal static class NativeResourceLogicalChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task UnlinkLivePayload()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        var first = NativeResourceMagicAccess.Pending(runtime);
        int calls = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref calls);
        using var load = (IDisposable)NativeResourceMagicAccess.Begin(runtime, first);
        var original = NativeResourceMagicAccess.Open(
            load,
            ResourceName,
            NativeResourceLogicalNames.Create,
            Marshal.GetFunctionPointerForDelegate(destructor)
        );
        NativeResourceMagicAccess.Publish(load, first);
        object payload = Call(
            Property(runtime, Domain),
            NativeResourceLogicalNames.Allocate,
            original.Type!,
            (nuint)PayloadBytes
        )!;
        Task retirement = (Task)Call(runtime.Modules, Retire, first.Image)!;
        try
        {
            // The physical worker may not have started; logical names must
            // already be gone when the actual registry retirement call returns.
            NativeResourceLifetimeAccess.Check(Call(
                NativeResourceMagicAccess.Table(runtime),
                Find,
                ModuleName,
                ResourceName
            ) is null);
            NativeResourceLifetimeAccess.Check(!retirement.IsCompleted && !first.Owner.Disposed && calls == 0);
            var next = NativeResourceMagicAccess.Pending(runtime);
            using var nextLoad = (IDisposable)NativeResourceMagicAccess.Begin(runtime, next);
            var created = NativeResourceMagicAccess.Open(nextLoad, ResourceName, CreateOrTakeover);
            NativeResourceLifetimeAccess.Check(created.Type is not null && created.Tried == Create
                && !ReferenceEquals(created.Type, original.Type));
            NativeResourceMagicAccess.Publish(nextLoad, next);
            NativeResourceLifetimeAccess.Check(ReferenceEquals(created.Type,
                Call(
                    NativeResourceMagicAccess.Table(runtime),
                    Find,
                    ModuleName,
                    ResourceName
                )));
            await NativeResourceMagicAccess.Retire(runtime, next);
            NativeResourceLifetimeAccess.Check(!first.Owner.Disposed);
        }
        finally
        {
            Call(payload, Release);
            await ((Task)Property(payload, Retired)).WaitAsync(Deadline);
            await retirement.WaitAsync(Deadline);
            GC.KeepAlive(destructor);
        }
        NativeResourceLifetimeAccess.Check(first.Owner.Disposed && calls == 1);
    }

    internal static async Task HeldCallbackPin()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        var first = NativeResourceMagicAccess.Pending(runtime);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int oldCalls = 0, newCalls = 0;
        Destructor oldDestructor = (_, _) =>
        {
            entered.TrySetResult();
            release.Wait();
            Interlocked.Increment(ref oldCalls);
        };
        Destructor newDestructor = (_, _) => Interlocked.Increment(ref newCalls);
        using var oldLoad = (IDisposable)NativeResourceMagicAccess.Begin(runtime, first);
        var original = NativeResourceMagicAccess.Open(
            oldLoad,
            ResourceName,
            NativeResourceLogicalNames.Create,
            Marshal.GetFunctionPointerForDelegate(oldDestructor)
        );
        NativeResourceMagicAccess.Publish(oldLoad, first);
        object payload = Call(
            Property(runtime, Domain),
            NativeResourceLogicalNames.Allocate,
            original.Type!,
            (nuint)PayloadBytes
        )!;
        NativeResourcePendingImage? next = null;
        Task? publication = null, retirement = null;
        IDisposable? newLoadLease = null;
        try
        {
            Call(payload, Release);
            await entered.Task.WaitAsync(Deadline);
            next = NativeResourceMagicAccess.Pending(runtime);
            object newLoad = NativeResourceMagicAccess.Begin(runtime, next);
            newLoadLease = (IDisposable)newLoad;
            var replacement = NativeResourceMagicAccess.Open(
                newLoad,
                ResourceName,
                Takeover,
                Marshal.GetFunctionPointerForDelegate(newDestructor)
            );
            NativeResourceLifetimeAccess.Check(ReferenceEquals(original.Type, replacement.Type) && replacement.Tried == Takeover);
            NativeResourcePendingImage target = next;
            publication = Task.Run(() => NativeResourceMagicAccess.Publish(newLoad, target));
            // Publication must not wait for user C. The selected old callback
            // keeps its own actual image pin after its short reader exits.
            await publication.WaitAsync(Deadline);
            retirement = (Task)Call(runtime.Modules, Retire, first.Image)!;
            NativeResourceLifetimeAccess.Check(!retirement.IsCompleted && !first.Owner.Disposed);
            NativeResourceLifetimeAccess.Check(ReferenceEquals(replacement.Type,
                Call(
                    NativeResourceMagicAccess.Table(runtime),
                    Find,
                    ModuleName,
                    ResourceName
                )));
        }
        finally
        {
            release.Set();
            await ((Task)Property(payload, Retired)).WaitAsync(Deadline);
            if (publication is not null) await publication.WaitAsync(Deadline);
            retirement ??= (Task)Call(runtime.Modules, Retire, first.Image)!;
            await retirement.WaitAsync(Deadline);
            newLoadLease?.Dispose();
            if (next is not null)
            {
                ((IDisposable)next.Reservation).Dispose();
                await NativeResourceMagicAccess.Retire(runtime, next);
            }
            GC.KeepAlive(oldDestructor);
            GC.KeepAlive(newDestructor);
        }
        NativeResourceLifetimeAccess.Check(first.Owner.Disposed && oldCalls == 1 && newCalls == 0);
    }
}
