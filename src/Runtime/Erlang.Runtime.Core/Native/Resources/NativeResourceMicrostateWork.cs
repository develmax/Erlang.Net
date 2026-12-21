namespace Erlang;

// A prepared temporary request only. Permanent accounting records never retain it.
internal sealed class NativeResourceMicrostateWork
{
    private readonly RuntimeMicrostateRequest request;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int state = NativeResourceLifetimeNames.PreparedMicrostate989;
    internal NativeResourceDomain Owner { get; }
    internal LinkedListNode<NativeResourceMicrostateWork> Node { get; }
    internal Task Completion => completion.Task;
    internal bool IsPrepared => Volatile.Read(ref state) == NativeResourceLifetimeNames.PreparedMicrostate989;

    internal NativeResourceMicrostateWork(NativeResourceDomain owner, RuntimeMicrostateRequest request)
    {
        Owner = owner;
        this.request = request;
        Node = new(this);
    }

    internal void Publish() => Owner.PublishMicrostate989(this);

    internal bool TryMarkPublished() => Interlocked.CompareExchange(
        ref state,
        NativeResourceLifetimeNames.QueuedMicrostate989,
        NativeResourceLifetimeNames.PreparedMicrostate989
    ) == NativeResourceLifetimeNames.PreparedMicrostate989;

    internal void AbortPrepared(Exception failure)
    {
        if (Interlocked.CompareExchange(
            ref state,
            NativeResourceLifetimeNames.CompletedMicrostate989,
            NativeResourceLifetimeNames.PreparedMicrostate989
        ) == NativeResourceLifetimeNames.PreparedMicrostate989)
            completion.TrySetException(failure);
    }

    internal void Execute()
    {
        Owner.RequireMicrostateWorker989();
        if (Interlocked.CompareExchange(
            ref state,
            NativeResourceLifetimeNames.RunningMicrostate989,
            NativeResourceLifetimeNames.QueuedMicrostate989
        ) != NativeResourceLifetimeNames.QueuedMicrostate989)
            throw new InvalidOperationException(RuntimeMicrostateNames.ThreadMismatch);
        try
        {
            request.Auxiliary989();
            completion.TrySetResult();
        }
        catch (Exception failure)
        {
            try
            {
                request.Failure(failure);
            }
            finally
            {
                completion.TrySetException(failure);
            }
        }
        finally
        {
            Volatile.Write(ref state, NativeResourceLifetimeNames.CompletedMicrostate989);
        }
    }

    internal void FailQueued(Exception failure)
    {
        if (Interlocked.CompareExchange(
            ref state,
            NativeResourceLifetimeNames.CompletedMicrostate989,
            NativeResourceLifetimeNames.QueuedMicrostate989
        ) != NativeResourceLifetimeNames.QueuedMicrostate989)
            return;
        try
        {
            request.Failure(failure);
        }
        finally
        {
            completion.TrySetException(failure);
        }
    }
}
