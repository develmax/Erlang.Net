namespace Erlang;

internal sealed partial class NativeResourceTypeTable(ProcessRuntime runtime, NativeResourceDomain domain)
{
    private readonly ReaderWriterLockSlim callbackGate = new(LockRecursionPolicy.SupportsRecursion);
    private readonly LinkedList<NativeResourceType> committed = new();
    private bool closing;

    internal NativeResourceType? Find527(string module, string name)
    {
        lock (namesGate529)
        {
            if (closing) return null;
            foreach (NativeResourceType type in committed)
                if (type.Module527 == module && type.Name == name) return type;

            return null;
        }
    }

    internal NativeResourceType? FindPending527(string module, string name)
    {
        lock (namesGate529)
        {
            if (closing) return null;
            foreach (NativeResourceType type in committed)
                if (type.Module527 == module && type.Name == name)
                {
                    type.RetainPending527();

                    return type;
                }

            return null;
        }
    }

    internal NativeResourceLoadTransaction BeginLoad527(
        NifNativeResourceImage image, NifImageBindingReservation reservation)
    {
        if (!ReferenceEquals(image.Runtime, runtime)) throw new ArgumentException(NativeResourceLifetimeNames.Foreign);

        domain.BeginTypeLoad527();
        NifResourceImagePin? pin = null;
        try
        {
            pin = image.Image.NifBindings.RetainLoadingResource527(reservation);
            image.Image.NifBindings.BindResourceNames529(this, reservation);

            return new(
                this,
                domain,
                image,
                pin
            );
        }
        catch (Exception failure)
        {
            Exception? pinFailure = null, domainFailure = null;
            try
            {
                pin?.Dispose();
            }
            catch (Exception error)
            {
                pinFailure = error;
            }
            try
            {
                domain.EndTypeLoad527();
            }
            catch (Exception error)
            {
                domainFailure = error;
            }
            if (pinFailure is not null || domainFailure is not null)
            {
                var failures = new List<Exception> { failure };
                if (pinFailure is not null) failures.Add(pinFailure);
                if (domainFailure is not null) failures.Add(domainFailure);
                throw new AggregateException(failures);
            }
            throw;
        }
    }

    internal void ValidatePublication527()
    {
        if (closing) throw new ObjectDisposedException(NativeResourceLifetimeNames.Closed);
    }

    internal void EnterRead527() => callbackGate.EnterReadLock();

    internal void LeaveRead527() => callbackGate.ExitReadLock();

    internal void EnterWrite527() => callbackGate.EnterWriteLock();

    internal void LeaveWrite527() => callbackGate.ExitWriteLock();

    // Caller owns the publication writer scope. All nodes/versions were allocated
    // before the actual image binding monitor is entered.
    internal void Commit527(List<NativeResourceTypeOpen> opens, int count)
    {
        for (int index = count - 1; index >= 0; index--)
        {
            NativeResourceTypeOpen opened = opens[index];
            if (opened.Created527) committed.AddFirst(opened.Node527!);
            opened.Previous527 = opened.Type527.Install527(this, opened.Version527);
        }
    }

    internal void RetireImage527(ModuleCodeImage image)
    {
        NativeResourceImageNamesRetirement names;
        using (names = PrepareImageNamesRetirement529(image))
            names.Commit529();
        names.Finish529();
    }

    internal void TryRetireEmpty527(NativeResourceType type)
    {
        bool detached = false;
        callbackGate.EnterWriteLock();
        try
        {
            lock (namesGate529)
            {
                if (type.DetachIfEmpty527(out _))
                {
                    committed.Remove(type);
                    detached = true;
                }
            }
        }
        finally
        {
            callbackGate.ExitWriteLock();
        }
        // Detach revoked future payload/pending admission. Transfer the domain's
        // last ownership outside callback/name locks before unregistering the
        // opaque token and releasing its callback-version/image pin.
        if (detached)
            domain.RetireDetachedType575(type);
    }

    internal void BeginClose527()
    {
        NativeResourceType[] candidates;
        callbackGate.EnterWriteLock();
        try
        {
            lock (namesGate529)
            {
                closing = true;
                candidates = committed.ToArray();
                foreach (NativeResourceType type in candidates) type.MarkImageRetired527();
            }
        }
        finally
        {
            callbackGate.ExitWriteLock();
        }
        foreach (NativeResourceType type in candidates) TryRetireEmpty527(type);
    }
}
