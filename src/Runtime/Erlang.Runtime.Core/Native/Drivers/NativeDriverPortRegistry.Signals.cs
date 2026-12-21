namespace Erlang;

internal sealed partial class NativeDriverPortRegistry
{
    internal void QueueCloseSignal(
        Term identity,
        Term reason,
        DriverParentPeerTransport transport,
        Pid? sender = null,
        RuntimeProcessPayload? reason641 = null
    )
    {
        RuntimeProcessPayload? queued641 = reason641?.Borrow641(null);
        try
        {
            lock (gate)
            {
                var row = Require(identity);
                if (sender is null)
                {
                    row.StopRequested = true;
                    row.Writable.TrySetResult();
                }
                // Keep a signal-owned borrow through the actual queue task.
                Task<Term> queued = EnqueueSignal454(
                    row,
                    sender,
                    false,
                    async () =>
                    {
                        lock (gate)
                        {
                            if (row.Closing || row.PhysicallyStopped)
                                return Term.A(ErlangBooleanAtoms.True);

                            row.SetReason641(reason, queued641);
                        }
                        await Close(row, transport).ConfigureAwait(false);

                        return Term.A(ErlangBooleanAtoms.True);
                    }
                );
                queued641?.CloseAfter641(queued);
            }
        }
        catch
        {
            queued641?.Close641();

            throw;
        }
    }
}
