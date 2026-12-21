namespace Erlang;

internal sealed class ErlDriverPdlServices
{
    private readonly object gate = new();
    private readonly Dictionary<nint, ErlDriverPdl> locks = new();
    private readonly Dictionary<nint, ErlDriverPdl> ports = new();
    private readonly Func<nint, ErlDriverPortReadLease?> acquire;
    private readonly ErlDriverServiceFault fault;
    private nint next;

    internal ErlDriverPdlServices(Func<nint, ErlDriverPortReadLease?> acquire, ErlDriverServiceFault fault)
    {
        this.acquire = acquire;
        this.fault = fault;
        Callbacks = new Dictionary<string, Delegate>(StringComparer.Ordinal)
        {
            [nameof(ErlDriverCallbackTypes.driver_pdl_create)] = new ErlDriverCallbackTypes.driver_pdl_create(Create),
            [nameof(ErlDriverCallbackTypes.driver_pdl_lock)] = new ErlDriverCallbackTypes.driver_pdl_lock(Lock),
            [nameof(ErlDriverCallbackTypes.driver_pdl_unlock)] = new ErlDriverCallbackTypes.driver_pdl_unlock(Unlock),
            [nameof(ErlDriverCallbackTypes.driver_pdl_get_refc)] = new ErlDriverCallbackTypes.driver_pdl_get_refc(Count),
            [nameof(ErlDriverCallbackTypes.driver_pdl_inc_refc)] = new ErlDriverCallbackTypes.driver_pdl_inc_refc(Retain),
            [nameof(ErlDriverCallbackTypes.driver_pdl_dec_refc)] = new ErlDriverCallbackTypes.driver_pdl_dec_refc(Release)
        };
    }

    internal IReadOnlyDictionary<string, Delegate> Callbacks { get; }

    private ErlDriverPdl Resolve(nint handle)
    {
        lock (gate)
        {
            if (!locks.TryGetValue(handle, out var value))
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);

            return value;
        }
    }

    private nint Create(nint port)
    {
        try
        {
            using var lease = acquire(port);
            if (lease is null) return nint.Zero;
            lock (gate)
            {
                if (ports.ContainsKey(port)) return nint.Zero;
                nint identity = checked(next + 1);
                var value = new ErlDriverPdl(identity, lease.Port, Destroy);
                locks.Add(identity, value);
                try
                {
                    ports.Add(port, value);
                }
                catch
                {
                    locks.Remove(identity);
                    throw;
                }
                next = identity;

                return identity;
            }
        }
        catch (Exception error)
        {
            fault.Record(error);

            return nint.Zero;
        }
    }

    private void Destroy(ErlDriverPdl value)
    {
        lock (gate)
        {
            if (!locks.TryGetValue(value.Identity, out var current) || !ReferenceEquals(value, current))
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            locks.Remove(value.Identity);
        }
    }

    internal void ReleasePort(nint port)
    {
        ErlDriverPdl? value;
        lock (gate)
        {
            if (!ports.Remove(port, out value)) return;
        }
        value.ReleasePort();
    }

    private void Lock(nint handle)
    {
        try
        {
            Resolve(handle).Lock();
        }
        catch (Exception error)
        {
            fault.Record(error);
        }
    }

    private void Unlock(nint handle)
    {
        // Unlock remains available after port admission closes; it must not
        // acquire a now-closed port read lease while close waits for this lock.
        try
        {
            Resolve(handle).Unlock();
        }
        catch (Exception error)
        {
            fault.Record(error);
        }
    }

    private nint Count(nint handle)
    {
        try
        {
            return checked((nint)Resolve(handle).ReferenceCount);
        }
        catch (Exception error)
        {
            fault.Record(error);

            return -1;
        }
    }

    private nint Retain(nint handle)
    {
        try
        {
            return checked((nint)Resolve(handle).Retain());
        }
        catch (Exception error)
        {
            fault.Record(error);

            return -1;
        }
    }

    private nint Release(nint handle)
    {
        try
        {
            return checked((nint)Resolve(handle).Release());
        }
        catch (Exception error)
        {
            fault.Record(error);

            return -1;
        }
    }

    internal ErlDriverPdl? RetainForAsync(nint port)
    {
        lock (gate)
        {
            if (!ports.TryGetValue(port, out var value)) return null;
            value.Retain();

            return value;
        }
    }

    internal ErlDriverPdl? LockForMonitor(nint port)
    {
        var value = RetainForAsync(port);
        // Never wait for queueGate while holding the registry gate: final
        // Unlock can destroy the last PDL reference and remove its registry row.
        value?.LockRetained();

        return value;
    }

    internal void RequireDrained()
    {
        lock (gate)
            if (locks.Count != 0 || ports.Count != 0)
                throw new InvalidOperationException(ErlDriverHostNames.Closed);
    }
}
