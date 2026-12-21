using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

// Real suspend_process ACKs/cancellation with actual native payload/image roots.
// The old821 reserve/admit/race controls remain in the same permanent mode.
internal static class SuspensionAckAsyncChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task Run(bool owned)
    {
        await SuspensionAckTraceChecks.Run(owned);
        foreach (int mode in new[] { SuspensionAckAsyncNames.Ack, SuspensionAckAsyncNames.RequesterDeath,
            SuspensionAckAsyncNames.TargetDeath, SuspensionAckAsyncNames.VmDispose })
            await One(owned, mode);
    }

    private static async Task One(bool owned, int mode)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
        var provider = Provider(runtime);
        int destroyed = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref destroyed);
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        Marshal.WriteByte(
            (nint)Property(payload, SuspensionRootLeaseNames.Pointer),
            SuspensionAckAsyncNames.SentinelIndex,
            SuspensionRootLeaseNames.Sentinel
        );
        BitString binary = Binary(runtime, payload);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var target = runtime.Spawn(async context =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(context.Cancellation);
            if (mode == SuspensionAckAsyncNames.TargetDeath)
                throw new ErlangException(Term.A(SuspensionAckAsyncNames.TargetExit));
            await context.ExecutionCheckpoint();

            return Nil.Value;
        });
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        bool nativeReleased = false;
        Task? imageRetirement = null;
        try
        {
            await entered.Task.WaitAsync(Deadline);
            await requester.InvokeAsync(async context =>
            {
                using var host = new NativeTermHostScope524(runtime);
                Term response = await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    SuspensionAckAsyncNames.Suspend,
                    target.Pid,
                    Term.List(Term.Tuple(Term.A(SuspensionAckAsyncNames.Asynchronous), binary))
                );
                Check(response.Equals(Term.A(SuspensionAckAsyncNames.True)));
                Call(
                    Property(context, SuspensionAckAsyncNames.Heap),
                    SuspensionAckAsyncNames.Collect,
                    true,
                    SuspensionAckAsyncNames.FullSweep
                );

                return Nil.Value;
            });
            // The actual request has returned; the target has not checkpointed.
            // Remove the producer and request real provider-image retirement.
            Call(payload, SuspensionRootLeaseNames.ReleaseNative);
            nativeReleased = true;
            imageRetirement = (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
            Check(destroyed == SuspensionAckAsyncNames.NotDestroyed && !imageRetirement.IsCompleted && !provider.Owner.Disposed);
            Check(binary.ToArray()[SuspensionAckAsyncNames.SentinelIndex] == SuspensionRootLeaseNames.Sentinel);
            if (mode == SuspensionAckAsyncNames.RequesterDeath)
            {
                await requester.DisposeAsync();
                // Cancellation must retire the ACK root while the VM is alive.
                await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
                await imageRetirement.WaitAsync(Deadline);
                Check(destroyed == SuspensionAckAsyncNames.DestroyedOnce && provider.Owner.Disposed);
                release.TrySetResult();
                await target.Completion.WaitAsync(Deadline);
            }
            else if (mode == SuspensionAckAsyncNames.VmDispose)
            {
                await runtime.DisposeAsync();
                await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
                await imageRetirement.WaitAsync(Deadline);
                Check(destroyed == SuspensionAckAsyncNames.DestroyedOnce && provider.Owner.Disposed);
            }
            else
            {
                release.TrySetResult();
                await requester.InvokeAsync(async context =>
                {
                    using var host = new NativeTermHostScope524(runtime);
                    TupleTerm? ack = await context.ReceiveAsync(message => message as TupleTerm, Deadline);
                    Check(ack is not null && ack.Items.Count == SuspensionAckAsyncNames.AckArity
                        && ack.Items[SuspensionAckAsyncNames.TagIndex] is BitString actual
                        && actual.ToArray()[SuspensionAckAsyncNames.SentinelIndex] == SuspensionRootLeaseNames.Sentinel
                        && ack.Items[SuspensionAckAsyncNames.StatusIndex].Equals(Term.A(mode == SuspensionAckAsyncNames.TargetDeath
                            ? SuspensionAckAsyncNames.Exited : SuspensionAckAsyncNames.Suspended)));
                    if (mode == SuspensionAckAsyncNames.Ack)
                        await runtime.Modules.Call(
                            context,
                            ErlangModuleNames.Module,
                            SuspensionAckAsyncNames.Resume,
                            target.Pid
                        );

                    return Nil.Value;
                });
                await requester.InvokeAsync(context =>
                {
                    Call(
                        Property(context, SuspensionAckAsyncNames.Heap),
                        SuspensionAckAsyncNames.Collect,
                        true,
                        SuspensionAckAsyncNames.FullSweep
                    );

                    return Task.FromResult<Term>(Nil.Value);
                });
                await target.Completion.WaitAsync(Deadline);
                await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
                await imageRetirement.WaitAsync(Deadline);
                Check(destroyed == SuspensionAckAsyncNames.DestroyedOnce && provider.Owner.Disposed);
            }
        }
        finally
        {
            release.TrySetResult();
            if (!nativeReleased) Call(payload, SuspensionRootLeaseNames.ReleaseNative);
            await runtime.DisposeAsync();
            await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
            imageRetirement ??= (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
            await imageRetirement.WaitAsync(Deadline);
            GC.KeepAlive(binary);
            GC.KeepAlive(destructor);
        }
    }
}
