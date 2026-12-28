namespace Erlang;

public sealed partial class ProcessRuntime
{
    private DirtyNativeOwner? dirtyNative419;

    internal ValueTask<Term> ScheduleDirtyNative419(
        ProcessContext context,
        DirtyNativeKind kind,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        Func<ProcessContext, IReadOnlyList<Term>, Term> body,
        Action<Task>? physicalSettlement521 = null
    )
    {
        DirtyNativeOwner owner;
        lock (gate)
        {
            if (!ReferenceEquals(context.Runtime, this)) throw new ArgumentException(DirtyNativeNames.Foreign, nameof(context));
            RequireEtsFoundationActor(context);
            context.Cancellation.ThrowIfCancellationRequested();
            owner = GetDirtyNativeOwner419();
        }

        var scheduler = context.ActorTaskScheduler ?? throw new InvalidOperationException(DirtyNativeNames.NoContext);
        Task<Term> pending = owner.Enqueue(
            context,
            kind,
            module,
            function,
            arguments,
            body,
            physicalSettlement521
        );

        // The physical callback stays on its owned CPU/IO worker. Its process
        // must still admit ordered control signals on an actual normal turn.
        // In particular, exit cannot wait for an alive_waitexiting body to return.
        if (RuntimeActorExecutionTurn.IsOwnedBy(context)
            && ReferenceEquals(TaskScheduler.Current, scheduler)
            && SynchronizationContext.Current is null)
            return AwaitDirtyCompletion(context, pending, requireResume: true);

        return new(scheduler.Invoke(() => AwaitDirtyCompletion(context, pending, requireResume: false)));
    }

    private static async ValueTask<Term> AwaitDirtyCompletion(ProcessContext context, Task<Term> pending, bool requireResume)
    {
        var wait = context.Mailbox.WaitForControlCompletion(pending, context.Cancellation);
        // Avoid an extra normal dispatch just to install the signal wait.
        // Even a worker that finished before the wait must hand the result
        // back on a fresh normal turn.
        if (requireResume && wait.IsCompleted)
            await Task.Yield();
        await wait;
        context.Cancellation.ThrowIfCancellationRequested();

        return await pending;
    }

    private Task CloseDirtyNative419() => dirtyNative419?.BeginClose() ?? Task.CompletedTask;

    private Task DrainDirtyNative419()
    {
        lock (gate) return CloseDirtyNative419();
    }

    private bool DirtyNativeRetirementCompleted419 => dirtyNative419 is null || dirtyNative419.Completion.IsCompletedSuccessfully;

    private Task DirtyNativeProcessRetirement419(ProcessContext context, Task previous)
    {
        if (dirtyNative419 is null) return previous;
        Task own = dirtyNative419.DrainProcess(context);
        Task global = context.Self.Equals(InitializationPid) ? dirtyNative419.BeginClose() : Task.CompletedTask;

        return Task.WhenAll(previous, own, global);
    }
}
