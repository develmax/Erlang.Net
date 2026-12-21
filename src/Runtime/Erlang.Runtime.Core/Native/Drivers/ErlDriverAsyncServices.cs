using System.Runtime.InteropServices;

namespace Erlang;

internal sealed partial class ErlDriverAsyncServices
{
    private readonly object gate = new();
    private readonly Dictionary<int, ErlDriverAsyncJob> pending = new();
    private readonly Func<nint, ErlDriverPortReadLease?> acquire;
    private readonly ErlDriverThreadBridge bridge;
    private readonly ErlDriverTermTokens tokens;
    private readonly ErlDriverPortJobs jobs;
    private readonly ErlDriverPdlServices pdl;
    private readonly ErlDriverServiceFault fault;
    private readonly ErlDriverNativeAsyncPool? pool;
    private int next;
    private bool closing;

    internal ErlDriverAsyncServices(
        Func<nint, ErlDriverPortReadLease?> acquire,
        ErlDriverThreadBridge bridge,
        ErlDriverTermTokens tokens,
        uint asyncThreads,
        ErlDriverPortJobs jobs,
        ErlDriverPdlServices pdl,
        ErlDriverServiceFault fault
    )
        : this(
            acquire,
            bridge,
            tokens,
            asyncThreads,
            jobs,
            pdl,
            fault,
            false
        )
    { }

    private ErlDriverAsyncServices(
        Func<nint, ErlDriverPortReadLease?> acquire,
        ErlDriverThreadBridge bridge,
        ErlDriverTermTokens tokens,
        uint asyncThreads,
        ErlDriverPortJobs jobs,
        ErlDriverPdlServices pdl,
        ErlDriverServiceFault fault,
        bool accounted1151
    )
    {
        accountingConfigured1151 = accounted1151;
        this.acquire = acquire;
        this.bridge = bridge;
        this.tokens = tokens;
        this.jobs = jobs;
        this.pdl = pdl;
        this.fault = fault;
        Callbacks = new Dictionary<string, Delegate>(StringComparer.Ordinal)
        {
            [nameof(ErlDriverCallbackTypes.driver_async_port_key)] = new ErlDriverCallbackTypes.driver_async_port_key(PortKey),
            [nameof(ErlDriverCallbackTypes.driver_async)] = new ErlDriverCallbackTypes.driver_async(Submit)
        };
        if (asyncThreads != 0)
        {
            if (accounted1151) accounting1151 = new(
                bridge,
                asyncThreads,
                Completed,
                fault
            );
            else pool = new(
                bridge,
                asyncThreads,
                Completed,
                fault
            );
        }
    }

    internal IReadOnlyDictionary<string, Delegate> Callbacks { get; }
    internal ErlDriverNativeAsyncPool? NativeOwner => pool;

    private uint PortKey(nint port)
    {
        try
        {
            using var lease = acquire(port);
            if (lease is null) return 0;

            return unchecked((uint)((PortTerm)tokens.Resolve(lease.Port.PortTerm)).Id);
        }
        catch (Exception error)
        {
            fault.Record(error);

            return 0;
        }
    }

    private static ErlDriverAsyncNativeTypes.Work Work(nint pointer)
        => Marshal.GetDelegateForFunctionPointer<ErlDriverAsyncNativeTypes.Work>(pointer);

    private int Submit(
        nint port,
        nint key,
        nint invoke,
        nint data,
        nint free
    )
    {
        ErlDriverImageLease? imageLease = null;
        ErlDriverPdl? heldPdl = null;
        ErlDriverAsyncJob? job = null;
        bool accepted = false;
        try
        {
            using var lease = acquire(port);
            if (lease is null || invoke == nint.Zero) return -1;
            ErlDriverPort owner = lease.Port;
            var invoker = Work(invoke);
            var freer = free == nint.Zero ? null : Work(free);
            lock (gate) ObjectDisposedException.ThrowIf(closing, this);
            if (pool is null && accounting1151 is null)
            {
                if (key != nint.Zero) Marshal.WriteInt32(key, 0);
                invoker(data);
                bool delivered;
                try
                {
                    delivered = owner.ReadyAsync(data, ErlDriverThreadRole.IsSchedulerThread,
                                       ErlDriverPortTurn.CallerFor(port, 0));
                }
                catch (ErlDriverSourceBadArgument)
                {
                    delivered = false;
                }
                if (!delivered) freer?.Invoke(data);

                return 0;
            }
            imageLease = owner.AcquireImageWork();
            heldPdl = pdl.RetainForAsync(port);
            uint lane;
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(closing, this);
                int identity = next == int.MaxValue ? 1 : next + 1;
                while (pending.ContainsKey(identity)) identity = identity == int.MaxValue ? 1 : identity + 1;
                next = identity;
                lane = key == nint.Zero ? (uint)identity % AsyncLanes1151
                    : unchecked((uint)Marshal.ReadInt32(key)) % AsyncLanes1151;
                if (key != nint.Zero) Marshal.WriteInt32(key, unchecked((int)lane));
                job = new(
                    identity,
                    owner,
                    data,
                    freer,
                    imageLease,
                    heldPdl
                );
                pending.Add(identity, job);
                ulong nativeOwner = bridge.ReadOwner();
                // Keep native acceptance and shutdown admission under one lock.
                // A worker completion may wait this lock, but submit never waits it.
                SubmitAsync1151(
                    lane,
                    nativeOwner,
                    checked((ulong)identity),
                    invoke,
                    data
                );
                accepted = true;
            }
            imageLease = null;
            heldPdl = null;

            return job.Identity;
        }
        catch (Exception error)
        {
            if (job is not null && !accepted)
                lock (gate) pending.Remove(job.Identity);
            fault.Record(error);

            return -1;
        }
        finally
        {
            if (!accepted)
            {
                try
                {
                    heldPdl?.Release();
                }
                catch (Exception error)
                {
                    fault.Record(error);
                }
                try
                {
                    imageLease?.Dispose();
                }
                catch (Exception error)
                {
                    fault.Record(error);
                }
            }
        }
    }

    private void Completed(ulong identity)
    {
        ErlDriverAsyncJob job;
        lock (gate)
        {
            if (identity > int.MaxValue || !pending.TryGetValue((int)identity, out job!) || job.Completed)
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            job.Completed = true;
        }
        try
        {
            _ = jobs.Post(
                job.Port.Identity,
                ErlDriverPortTaskKind.ReadyAsync,
                scheduler =>
            {
                bool delivered;
                try
                {
                    delivered = job.Port.ReadyAsync(job.Data, scheduler);
                }
                catch (ErlDriverSourceBadArgument)
                {
                    delivered = false;
                }
                if (delivered) Cleanup(job, false);

                return delivered;
            },
                () => Cleanup(job, true)
            );
        }
        catch (Exception error)
        {
            // Fatal admission failure is preserved, but cannot strand accepted
            // native data/image/PDL ownership behind an unfinishable Done task.
            fault.Record(error);
            Cleanup(job, true);
        }
    }

    private void Cleanup(ErlDriverAsyncJob job, bool freeData)
    {
        if (Interlocked.Exchange(ref job.Cleaned, 1) != 0) return;
        var failures = new List<Exception>();
        try
        {
            if (freeData && job.Free is not null)
            {
                using var owner = job.Port.EnterImageOwner();
                job.Free(job.Data);
            }
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        try
        {
            job.Pdl?.Release();
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        try
        {
            job.Image.Dispose();
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        lock (gate)
        {
            if (failures.Count == 0) job.Done.TrySetResult();
            else job.Done.TrySetException(new AggregateException(failures));
            pending.Remove(job.Identity);
        }
        foreach (var failure in failures) fault.Record(failure);
    }

    internal async Task CloseAsync()
    {
        lock (gate) closing = true;
        if (pool is not null) await pool.CloseAsync().ConfigureAwait(false);
        if (accounting1151 is not null) await accounting1151.CloseAsync().ConfigureAwait(false);
        Task[] completions;
        lock (gate) completions = pending.Values.Select(job => job.Done.Task).ToArray();
        await Task.WhenAll(completions).ConfigureAwait(false);
        if (fault.Failure is { } failure) throw new IOException(ErlDriverHostNames.Closed, failure);
    }
}
