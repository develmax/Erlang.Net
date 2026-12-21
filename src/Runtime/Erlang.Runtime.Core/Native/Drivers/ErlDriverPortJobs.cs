namespace Erlang;

// Native readiness producers ask the actual parent VM dispatcher for a turn.
// Only its authenticated InvokePortTask permit invokes a native callback. This
// preserves the normal scheduler role without inventing one on a timer thread.
internal sealed class ErlDriverPortJobs
{
    private readonly object gate = new();
    private readonly Dictionary<ulong, ErlDriverPortJob> jobs = new();
    private readonly ErlDriverHostPeer peer;
    private readonly ErlDriverServiceFault fault;
    private ulong next;
    private bool closing;

    internal ErlDriverPortJobs(ErlDriverHostPeer peer, ErlDriverServiceFault fault)
    {
        this.peer = peer;
        this.fault = fault;
    }

    internal Task Post(
        ErlDriverPortIdentity port,
        ErlDriverPortTaskKind kind,
        Func<bool, bool> invoke,
        Action? drop = null
    )
    {
        ErlDriverPortJob job;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            ulong identity = checked(next + 1);
            job = new(
                identity,
                port,
                kind,
                invoke,
                drop
            );
            jobs.Add(identity, job);
            next = identity;
            try
            {
                bool suppress = !ExecutionContext.IsFlowSuppressed();
                AsyncFlowControl flow = default;
                try
                {
                    if (suppress) flow = ExecutionContext.SuppressFlow();
                    _ = Drive(job);
                }
                finally
                {
                    if (suppress) flow.Undo();
                }
            }
            catch
            {
                jobs.Remove(identity);
                throw;
            }
        }
        job.Start.TrySetResult();

        return job.Done.Task;
    }

    private async Task Drive(ErlDriverPortJob job)
    {
        await job.Start.Task.ConfigureAwait(false);
        Exception? failure = null;
        try
        {
            var reply = await peer.RequestAsync(
                ErlDriverHostOperation.SchedulePortTask,
                job.Port.Driver,
                job.Port.Port,
                0,
                (uint)job.Kind,
                null,
                ErlDriverPrimitiveWire.Encode(job.Identity),
                CancellationToken.None
            ).ConfigureAwait(false);
            if (reply.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            lock (gate)
                if (!job.Invoked && !job.Canceled) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        }
        catch (Exception error)
        {
            failure = error;
            fault.Record(error);
        }
        finally
        {
            bool invoked;
            lock (gate)
            {
                invoked = job.Invoked;
                if (!invoked) job.Canceled = true;
            }
            // A transport failure can settle SchedulePortTask while an already
            // admitted callback still owns its native data. Never free underneath it.
            if (invoked) await job.InvocationDone.Task.ConfigureAwait(false);
            try
            {
                Drop(job);
            }
            catch (Exception error)
            {
                failure = failure is null ? error : new AggregateException(failure, error);
                fault.Record(error);
            }
            lock (gate)
            {
                if (failure is null) job.Done.TrySetResult();
                else job.Done.TrySetException(failure);
                jobs.Remove(job.Identity);
            }
        }
    }

    private void Drop(ErlDriverPortJob job)
    {
        Action? cleanup;
        lock (gate)
        {
            if (job.Dropped) return;
            job.Dropped = true;
            cleanup = job.Drop;
        }
        cleanup?.Invoke();
    }

    internal ErlDriverHostFrame Invoke(ErlDriverHostFrame request)
    {
        if (request.Operation != ErlDriverHostOperation.InvokePortTask || request.Actor != 0
            || request.Name is not null || !request.SchedulerThread)
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        ulong identity = ErlDriverPrimitiveWire.Decode<ulong>(request.Data);
        ErlDriverPortJob job;
        bool canceled;
        lock (gate)
        {
            if (!jobs.TryGetValue(identity, out job!) || job.Invoked || request.Driver != job.Port.Driver
                || request.Port != job.Port.Port || request.Command != (uint)job.Kind)
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            job.Invoked = true;
            canceled = job.Canceled;
        }
        try
        {
            using var nativeRole = new ErlDriverThreadRole(request.SchedulerThread);
            bool delivered = false;
            if (!canceled)
            {
                try
                {
                    delivered = job.Invoke(request.SchedulerThread);
                }
                catch (ErlDriverSourceBadArgument) { }
            }
            if (delivered)
            {
                // Invoke owns data after successful delivery (ready_async callback
                // gets its real ownership); a skipped callback uses Drop instead.
                lock (gate) job.Dropped = true;
            }
            else Drop(job);

            return request with { Kind = ErlDriverHostKind.Response, NativeResult = 0, Name = null, Data = null };
        }
        finally
        {
            job.InvocationDone.TrySetResult();
        }
    }

    internal Task CloseAsync()
    {
        lock (gate)
        {
            closing = true;
            foreach (var job in jobs.Values)
                if (!job.Invoked) job.Canceled = true;

            return Task.WhenAll(jobs.Values.Select(job => job.Done.Task));
        }
    }
}
