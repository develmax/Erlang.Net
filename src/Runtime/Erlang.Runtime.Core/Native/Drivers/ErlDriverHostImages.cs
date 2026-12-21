namespace Erlang;

// Child-private authenticated objects, never a second VM's Windows DLL list.
// Main VM DDLL state chooses when to load/unload; this owner performs the real
// native admission, callback scopes and physical image retirement.
internal sealed class ErlDriverHostImages
{
    private readonly object gate = new();
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly Dictionary<ulong, ErlDriverHostImageRow> images = new();
    private ErlDriverThreadBridge? bridge;
    private ErlDriverCallbackTable? callbacks;
    private ErlDriverAbiLayout? layout;
    private ulong lastIdentity;
    private bool closing;
    private Func<ErlDriverLinkedInitialization>? beginInitialization435;

    internal void Configure(
        ErlDriverThreadBridge bridge,
        ErlDriverCallbackTable callbacks,
        ErlDriverAbiLayout layout,
        Func<ErlDriverLinkedInitialization> beginInitialization435
    )
    {
        lock (gate)
        {
            if (this.bridge is not null || closing)
                throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
            this.bridge = bridge;
            this.callbacks = callbacks;
            this.layout = layout;
            this.beginInitialization435 = beginInitialization435 ?? throw new ArgumentNullException(nameof(beginInitialization435));
        }
    }

    internal ErlDriverImage WorkerImage(ulong identity)
    {
        lock (gate)
        {
            // Native workers can be created by entry.init and finish. Keep the
            // genuine staging/retiring owner until its last OS thread exits.
            if (!images.TryGetValue(identity, out var row) || row.Image is null)
                throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);

            return row.Image;
        }
    }

    internal ErlDriverImage PortImage(ulong identity)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            if (!images.TryGetValue(identity, out var row) || !row.Published || row.Image is null)
                throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);

            return row.Image;
        }
    }

    internal ErlDriverHostSlot PortSlot(ulong identity)
    {
        var image = PortImage(identity);

        return new(
            identity,
            image,
            image.Entry,
            image.DriverGate
        );
    }

    internal bool IsDynamicEntry(nint pointer)
    {
        lock (gate)
            return images.Values.Any(row => row.Image is not null && row.Image.Entry is not null
                && row.Image.Entry.EntryPointer == pointer);
    }

    internal async ValueTask<int> LoadAsync(
        ulong identity,
        byte[] name,
        byte[] nativePath,
        bool schedulerThread
    )
    {
        await operations.WaitAsync().ConfigureAwait(false);
        ErlDriverHostImageRow? row = null;
        try
        {
            ErlDriverCallbackTable table;
            ErlDriverAbiLayout abi;
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(closing, this);
                if (callbacks is null || layout is null || bridge is null || identity == 0 || identity <= lastIdentity)
                    throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
                table = callbacks;
                abi = layout;
                row = new(identity);
                images.Add(identity, row);
                lastIdentity = identity;
            }
            var path = ErlDriverPath.FromWire(nativePath);
            var admitted = await ErlDriverImage.LoadAsync(
                table,
                abi,
                path.WindowsPath,
                path.ByteCount,
                name,
                image => Enter(row, image),
                schedulerThread,
                beginInitialization435 ?? throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame)
            ).ConfigureAwait(false);
            if (admitted.Owner is null)
            {
                lock (gate) images.Remove(identity);

                return admitted.Error;
            }
            lock (gate)
            {
                // Close waits this real in-progress operation before collecting
                // owners; no image escapes shutdown between init and publication.
                row.Image = admitted.Owner;
                row.Published = true;
            }

            return ErlDriverLoadErrors.NoError;
        }
        catch
        {
            if (row is not null)
            {
                // LoadAsync itself joins failed native initialization cleanup.
                lock (gate) images.Remove(identity);
            }
            throw;
        }
        finally
        {
            operations.Release();
        }
    }

    private IDisposable Enter(ErlDriverHostImageRow row, ErlDriverImage image)
    {
        ErlDriverThreadBridge provider;
        lock (gate)
        {
            if (!images.TryGetValue(row.Identity, out var current) || !ReferenceEquals(current, row)
                || row.Image is not null && !ReferenceEquals(row.Image, image))
                throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
            row.Image = image;
            provider = bridge ?? throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
        }

        return new ErlDriverOwnerScope(provider, row.Identity);
    }

    internal async ValueTask UnloadAsync(ulong identity)
    {
        await operations.WaitAsync().ConfigureAwait(false);
        try
        {
            ErlDriverHostImageRow row;
            lock (gate)
            {
                if (!images.TryGetValue(identity, out row!) || row.Image is null || !row.Published)
                    throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
                row.Published = false;
            }
            await row.Image.UnloadAsync().ConfigureAwait(false);
            lock (gate) images.Remove(identity);
        }
        finally
        {
            operations.Release();
        }
    }

    internal async Task CloseAsync()
    {
        lock (gate) closing = true;
        await operations.WaitAsync().ConfigureAwait(false);
        try
        {
            ErlDriverHostImageRow[] owned;
            lock (gate)
            {
                owned = images.Values.ToArray();
                foreach (var row in owned) row.Published = false;
            }
            var failures = new List<Exception>();
            foreach (var row in owned)
            {
                try
                {
                    if (row.Image is not null) await row.Image.UnloadAsync().ConfigureAwait(false);
                    lock (gate) images.Remove(row.Identity);
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
            }
            if (failures.Count != 0) throw new AggregateException(failures);
        }
        finally
        {
            operations.Release();
        }
    }
}
