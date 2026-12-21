using System.Collections;
using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

// Additional real ACK publication states, never a new native borrowing capability.
internal static class SuspensionAckArgumentChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task Run(bool owned)
    {
        foreach (int mode in new[] { SuspensionAckArgumentNames.ActiveTarget, SuspensionAckArgumentNames.MissingTarget,
            SuspensionAckArgumentNames.UnreadRequesterDeath, SuspensionAckArgumentNames.MixedUnique })
            await One(owned, mode);
    }

    private static object? ReadStorage175(object heap, Term value)
        => heap.GetType().GetMethod(
            SuspensionAckArgumentNames.Storage,
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
        )!.Invoke(null, [value]);

    private static async Task One(bool owned, int mode)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
        var provider = Provider(runtime);
        int destroyed = 0, invoked = 0;
        Destructor destructor = (_, _) => Interlocked.Increment(ref destroyed);
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(destructor));
        Marshal.Copy(
            Enumerable.Repeat(SuspensionRootLeaseNames.Sentinel, PayloadBytes).ToArray(),
            0,
            (nint)Property(payload, SuspensionRootLeaseNames.Pointer),
            PayloadBytes
        );
        BitString binary = Binary(runtime, payload);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var target = runtime.Spawn(async context =>
        {
            entered.TrySetResult();
            if (mode != SuspensionAckArgumentNames.MissingTarget)
            {
                await release.Task.WaitAsync(context.Cancellation);
                await context.ExecutionCheckpoint();
            }

            return Nil.Value;
        });
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        RuntimeNodeFoundationHostActor? activator = null;
        Task? imageRetirement = null;
        bool nativeReleased = false;
        try
        {
            await entered.Task.WaitAsync(Deadline);
            if (mode == SuspensionAckArgumentNames.MissingTarget)
                await target.Completion.WaitAsync(Deadline);
            if (mode == SuspensionAckArgumentNames.ActiveTarget)
            {
                activator = new RuntimeNodeFoundationHostActor(runtime);
                await activator.InvokeAsync(async context =>
                {
                    Check((await runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        SuspensionAckArgumentNames.Suspend,
                        target.Pid,
                        Term.List(Term.A(SuspensionAckArgumentNames.Asynchronous))
                    )).Equals(Term.A(SuspensionAckArgumentNames.True)));

                    return Nil.Value;
                });
                release.TrySetResult();
                await Until(() => (bool)Call(Property(runtime, SuspensionAckArgumentNames.Suspensions),
                    SuspensionAckArgumentNames.IsActive, target.Pid)!);
            }

            await requester.InvokeAsync(async context =>
            {
                if (mode == SuspensionAckArgumentNames.MissingTarget)
                    Check((await runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        SuspensionAckArgumentNames.Alive,
                        target.Pid
                    )).Equals(Term.A(SuspensionAckArgumentNames.False)));
                object heap = Property(context, SuspensionAckArgumentNames.Heap);
                using var frame = (IDisposable)Call(heap, SuspensionAckArgumentNames.Enter)!;
                using var sourceHost = new NativeTermHostScope524(runtime);
                Term tag = binary;
                if (mode == SuspensionAckArgumentNames.MixedUnique)
                {
                    int slot = (int)Call(frame, SuspensionAckArgumentNames.Reserve)!;
                    var ordinary = (BitString)Call(
                        frame,
                        SuspensionAckArgumentNames.Adopt,
                        slot,
                        new BitString(Enumerable.Repeat(SuspensionRootLeaseNames.Sentinel, SuspensionAckArgumentNames.OrdinaryBytes).ToArray())
                    )!;
                    // Public stored identity; it has no Source recipe/capability.
                    // UID bytes are a value snapshot. Keep the actual resource
                    // in Environment to prove the real ACK custody contract.
                    var identity = new LocalFunctionIdentity(
                        Term.A(SuspensionAckArgumentNames.Mixed),
                        null,
                        0,
                        0,
                        (BitString)Call(
                            Property(runtime, Domain),
                            SuspensionAckArgumentNames.ResourceBinary,
                            payload,
                            (nint)Property(payload, SuspensionRootLeaseNames.Pointer),
                            (nuint)SuspensionAckArgumentNames.UniqueBytes
                        )!
                    );
                    var function = new FunctionTerm(
                        identity,
                        0,
                        [ordinary, binary],
                        (_, _) =>
                    {
                        Interlocked.Increment(ref invoked);

                        return ValueTask.FromResult<Term>(Nil.Value);
                    }
                    );
                    tag = Term.Tuple(Term.A(SuspensionAckArgumentNames.Mixed), function, ordinary);
                    // This is a Host call of an opaque BIF. Export actual cells
                    // through the real held frame; do not grant borrowed authority.
                    Check(ReadStorage175(heap, ordinary) is not null);
                    tag = (Term)Call(
                        heap,
                        SuspensionAckArgumentNames.Export,
                        frame,
                        tag
                    )!;
                    var exported = (TupleTerm)tag;
                    var exportedFunction = (FunctionTerm)exported.Items[SuspensionAckArgumentNames.FunctionIndex];
                    Check(ReadStorage175(heap, exported) is null
                        && ReadStorage175(heap, exportedFunction) is null
                        && ReadStorage175(heap, exportedFunction.Environment[0]) is null
                        && ReadStorage175(heap, exportedFunction.Environment[1]) is null
                        && ReadStorage175(heap, exported.Items[SuspensionAckArgumentNames.OrdinaryIndex]) is null);
                    // OTP copies uniq[16] into its function entry. The opaque
                    // callback/record identity stays unchanged; UID metadata
                    // is managed by value and must not retain the payload.
                    Check(ReferenceEquals(exportedFunction.LocalIdentity, identity)
                        && ReferenceEquals(exportedFunction.LocalIdentity!.Unique, identity.Unique)
                        && ReferenceEquals(Property(exportedFunction.Environment[1], SuspensionAckArgumentNames.NativeIdentity), payload)
                        && Property(identity.Unique, SuspensionAckArgumentNames.NativeIdentity) is null
                        && identity.Unique.ToArray().SequenceEqual(Enumerable.Repeat(
                            SuspensionRootLeaseNames.Sentinel, SuspensionAckArgumentNames.UniqueBytes)));
                    ReadTag(tag, mode);
                }
                Check((await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    SuspensionAckArgumentNames.Suspend,
                    target.Pid,
                    Term.List(Term.Tuple(Term.A(SuspensionAckArgumentNames.Asynchronous), tag))
                ))
                    .Equals(Term.A(SuspensionAckArgumentNames.True)));
                if (mode is SuspensionAckArgumentNames.ActiveTarget or SuspensionAckArgumentNames.MissingTarget)
                    Check(context.Mailbox.Count == 1);

                return Nil.Value;
            });
            await requester.InvokeAsync(context =>
            {
                Collect(context);

                return Task.FromResult<Term>(Nil.Value);
            });
            Call(payload, SuspensionRootLeaseNames.ReleaseNative);
            nativeReleased = true;
            imageRetirement = (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
            Check(destroyed == 0 && !imageRetirement.IsCompleted && !provider.Owner.Disposed);
            Check(binary.ToArray()[0] == SuspensionRootLeaseNames.Sentinel);
            release.TrySetResult();

            if (mode == SuspensionAckArgumentNames.UnreadRequesterDeath)
            {
                // Actual mailbox publication, not a synthetic ACK notification.
                await Until(async () => await requester.InvokeAsync(context => Task.FromResult(context.Mailbox.Count == 1)));
                Check(destroyed == 0 && !provider.Owner.Disposed);
                await requester.DisposeAsync();
            }
            else
            {
                await requester.InvokeAsync(async context =>
                {
                    // Explicit Host custody ends after all native tag reads in this command.
                    using var host = new NativeTermHostScope524(runtime);
                    Atom? observed = await context.ReceiveAsync<Atom>(
                        message =>
                    {
                        if (message is not TupleTerm ack || ack.Items.Count != SuspensionAckArgumentNames.AckArity)
                            return null;
                        Check(ack.Items[SuspensionAckArgumentNames.StatusIndex].Equals(Term.A(mode == SuspensionAckArgumentNames.MissingTarget
                            ? SuspensionAckArgumentNames.BadArgument : SuspensionAckArgumentNames.Suspended)));
                        Check(destroyed == 0 && !provider.Owner.Disposed);
                        ReadTag(ack.Items[SuspensionAckArgumentNames.TagIndex], mode);

                        return Term.A(SuspensionAckArgumentNames.True);
                    },
                        Deadline
                    );
                    Check(observed is { Name: SuspensionAckArgumentNames.True });
                    if (mode != SuspensionAckArgumentNames.MissingTarget)
                        Check((await runtime.Modules.Call(
                            context,
                            ErlangModuleNames.Module,
                            SuspensionAckArgumentNames.Resume,
                            target.Pid
                        )).Equals(Term.A(SuspensionAckArgumentNames.True)));

                    return Nil.Value;
                });
                if (activator is not null)
                    await activator.InvokeAsync(async context =>
                    {
                        Check((await runtime.Modules.Call(
                            context,
                            ErlangModuleNames.Module,
                            SuspensionAckArgumentNames.Resume,
                            target.Pid
                        )).Equals(Term.A(SuspensionAckArgumentNames.True)));

                        return Nil.Value;
                    });
                await requester.InvokeAsync(async context =>
                {
                    await AwaitReleasedMailbox(context);
                    Collect(context);

                    return Nil.Value;
                });
            }
            await target.Completion.WaitAsync(Deadline);
            await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
            await imageRetirement.WaitAsync(Deadline);
            Check(destroyed == 1 && provider.Owner.Disposed && invoked == 0);
        }
        finally
        {
            release.TrySetResult();
            if (!nativeReleased) Call(payload, SuspensionRootLeaseNames.ReleaseNative);
            await runtime.DisposeAsync();
            if (activator is not null) await activator.DisposeAsync();
            await ((Task)Property(payload, SuspensionRootLeaseNames.Retired)).WaitAsync(Deadline);
            imageRetirement ??= (Task)Call(provider.Bindings, SuspensionRootLeaseNames.RetireImage)!;
            await imageRetirement.WaitAsync(Deadline);
            GC.KeepAlive(binary);
            GC.KeepAlive(destructor);
        }
    }

    private static void ReadTag(Term tag, int mode)
    {
        if (mode != SuspensionAckArgumentNames.MixedUnique)
        {
            Check(tag is BitString binary && binary.ToArray()[0] == SuspensionRootLeaseNames.Sentinel);

            return;
        }
        Check(tag is TupleTerm { Items.Count: SuspensionAckArgumentNames.MixedArity });
        var tuple = (TupleTerm)tag;
        Check(tuple.Items[0].Equals(Term.A(SuspensionAckArgumentNames.Mixed)));
        Check(tuple.Items[SuspensionAckArgumentNames.FunctionIndex] is FunctionTerm);
        var function = (FunctionTerm)tuple.Items[SuspensionAckArgumentNames.FunctionIndex];
        Check(function.LocalIdentity is { Unique: { } unique } && unique.BitLength == SuspensionAckArgumentNames.UniqueBytes * SuspensionAckArgumentNames.BitsPerByte
            && unique.ToArray().SequenceEqual(Enumerable.Repeat(SuspensionRootLeaseNames.Sentinel, SuspensionAckArgumentNames.UniqueBytes)));
        Check(function.Environment.Count == 2 && function.Environment[0] is BitString environment
            && environment.ToArray().SequenceEqual(Enumerable.Repeat(SuspensionRootLeaseNames.Sentinel, SuspensionAckArgumentNames.OrdinaryBytes)));
        Check(function.Environment[1] is BitString resource
            && Property(resource, SuspensionAckArgumentNames.NativeIdentity) is not null
            && resource.ToArray().SequenceEqual(Enumerable.Repeat(SuspensionRootLeaseNames.Sentinel, PayloadBytes)));
        Check(tuple.Items[SuspensionAckArgumentNames.OrdinaryIndex] is BitString ordinary
            && ordinary.ToArray().SequenceEqual(Enumerable.Repeat(SuspensionRootLeaseNames.Sentinel, SuspensionAckArgumentNames.OrdinaryBytes)));
    }

    private static void Collect(ProcessContext context)
        => Call(
            Property(context, SuspensionAckArgumentNames.Heap),
            SuspensionAckArgumentNames.Collect,
            true,
            SuspensionAckArgumentNames.FullSweep
        );

    private static async Task AwaitReleasedMailbox(ProcessContext context)
    {
        object tracker = Property(context.Mailbox, SuspensionAckArgumentNames.Retirements);
        var pending = new List<Task>();
        lock (Field(tracker, SuspensionAckArgumentNames.Gate))
            foreach (string list in new[] { SuspensionAckArgumentNames.Active, SuspensionAckArgumentNames.Failed })
                foreach (object work in (IEnumerable)Field(tracker, list))
                    pending.Add((Task)Property(Property(work, SuspensionAckArgumentNames.Completion), SuspensionAckArgumentNames.Task));
        await Task.WhenAll(pending).WaitAsync(Deadline);
    }

    private static object Field(object target, string name)
        => target.GetType().GetField(name, Members)!.GetValue(target)!;

    private static Task Until(Func<bool> condition) => Until(() => Task.FromResult(condition()));

    private static async Task Until(Func<Task<bool>> condition)
    {
        DateTime deadline = DateTime.UtcNow + Deadline;
        while (!await condition())
        {
            Check(DateTime.UtcNow < deadline);
            await Task.Yield();
        }
    }
}
