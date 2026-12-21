namespace Erlang;

// Internal one-shot host-owned test gate, bound to exactly one parent peer.
// No callback, frame mutation, authority/session output, or synthetic result.
internal sealed class ErlDriverHostResponseGate : IDisposable
{
    private readonly object gate = new();
    private readonly ErlDriverHostOperation selected;
    private readonly bool armed;
    private readonly TaskCompletionSource<ErlDriverHostResponseWitness> reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ErlDriverHostPeer? owner;
    private bool held;
    private bool disposed;

    internal ErlDriverHostResponseGate(ErlDriverHostOperation selected, bool armed = true)
    {
        if (selected is not (ErlDriverHostOperation.AsyncAccountingCapture1151
            or ErlDriverHostOperation.AsyncAccountingApply1151
            or ErlDriverHostOperation.AsyncAccountingFinish1151
            or ErlDriverHostOperation.AsyncAccountingRelease1151))
            throw new ArgumentOutOfRangeException(nameof(selected));
        this.selected = selected;
        this.armed = armed;
    }

    internal Task<ErlDriverHostResponseWitness> Reached => reached.Task;

    internal void Bind(ErlDriverHostPeer peer)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (owner is not null) throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
            owner = peer;
        }
    }

    internal async ValueTask HoldAsync(
        ErlDriverHostPeer peer,
        ErlDriverHostResponseWitness witness,
        CancellationToken stopped
    )
    {
        lock (gate)
        {
            if (!ReferenceEquals(owner, peer)) throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
            if (disposed || !armed || held || release.Task.IsCompleted || witness.Operation != selected) return;
            if (witness.Request == 0 || witness.PendingCompletion.IsCompleted)
                throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
            held = true;
            reached.TrySetResult(witness);
        }
        await release.Task.WaitAsync(stopped).ConfigureAwait(false);
    }

    internal void Release() => release.TrySetResult();

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            release.TrySetResult();
            if (!held)
            {
                reached.TrySetException(new ObjectDisposedException(nameof(ErlDriverHostResponseGate)));
                _ = reached.Task.Exception;
            }
        }
    }
}
