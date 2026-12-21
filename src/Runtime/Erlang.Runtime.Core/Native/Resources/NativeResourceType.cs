using System.Runtime.InteropServices;

namespace Erlang;

internal sealed class NativeResourceType : IDisposable
{
    private readonly object gate = new();
    private readonly ProcessRuntime runtime;
    private NativeResourceCallbackVersion current;
    private NativeResourceTypeTable? table;
    private GCHandle handle;
    private long payloads, pending;
    private bool registered, ownerRetired;
    internal string Name { get; }
    internal string Module527 { get; }
    internal nint Token => GCHandle.ToIntPtr(handle);
    internal ProcessRuntime Runtime => runtime;
    // Resource-name publication/unlink serializes this read independently of
    // executing native callbacks; it never waits on a callback's type lock.
    internal ModuleCodeImage CurrentImageForNames529 => Volatile.Read(ref current).Image527.Image;
    internal ModuleCodeImage CurrentImage527
    {
        get
        {
            lock (gate) return current.Image527.Image;
        }
    }

    internal NativeResourceType(
        string name,
        NifNativeResourceImage image,
        nint destructor,
        nint stop,
        nint down,
        nint dynamicCall
    )
    {
        Name = name;
        Module527 = image.Image.Module;
        runtime = image.Runtime;
        current = new(image, new(
            destructor,
            stop,
            down,
            dynamicCall
        ));
        handle = GCHandle.Alloc(this);
        try
        {
            NativeResourceTypes.Register527(this);
        }
        catch
        {
            handle.Free();
            throw;
        }
    }

    internal void RetainPending527()
    {
        lock (gate)
        {
            if (!handle.IsAllocated) throw new ObjectDisposedException(NativeResourceLifetimeNames.Retired);
            pending = checked(pending + 1);
        }
    }

    internal void ReleasePending527()
    {
        NativeResourceTypeTable? owner;
        lock (gate)
        {
            if (pending == 0) throw new InvalidOperationException(NativeResourceLifetimeNames.Unbalanced);
            pending--;
            owner = ownerRetired && pending == 0 && payloads == 0 ? table : null;
        }
        owner?.TryRetireEmpty527(this);
    }

    internal NativeResourceCallbackVersion Install527(NativeResourceTypeTable owner,
        NativeResourceCallbackVersion version)
        => InstallUpgrade544(owner, version, retired: false);

    internal NativeResourceCallbackVersion InstallUpgrade544(
        NativeResourceTypeTable owner,
        NativeResourceCallbackVersion version,
        bool retired
    )
    {
        lock (gate)
        {
            NativeResourceCallbackVersion previous = current;
            current = version;
            table = owner;
            registered = true;
            ownerRetired = retired;

            return previous;
        }
    }

    internal void MarkImageRetired527()
    {
        lock (gate) ownerRetired = true;
    }

    internal bool DetachIfEmpty527(out NativeResourceCallbackVersion? release)
    {
        lock (gate)
        {
            release = null;
            if (!registered || !ownerRetired || payloads != 0 || pending != 0) return false;
            registered = false;
            release = current;

            return true;
        }
    }

    internal NativeResourceAllocationEpoch EnterAllocationEpoch527() => new(table);

    internal IDisposable RetainPayload524()
    {
        var lease = new NativeResourceTypeLease(this);
        NativeResourceTypeTable? owner = table;
        owner?.EnterRead527();
        try
        {
            lock (gate)
            {
                if (!handle.IsAllocated || ownerRetired && !registered)
                    throw new ObjectDisposedException(NativeResourceLifetimeNames.Retired);
                if (pending != 0 && !registered)
                    throw new NotSupportedException(NativeResourceMagicNames.AllocateDuringLoad);
                if (current.Callbacks527.Down != 0)
                    throw new NotSupportedException(NativeResourceMagicNames.MonitorStorage);
                long next = checked(payloads + 1);
                current.RequireReady527();
                payloads = next;
                lease.Admit524();
            }

            return lease;
        }
        finally
        {
            owner?.LeaveRead527();
        }
    }

    internal void ReleasePayload524()
    {
        NativeResourceCallbackVersion? release = null;
        NativeResourceTypeTable? owner;
        lock (gate)
        {
            if (payloads == 0) throw new InvalidOperationException(NativeResourceLifetimeNames.Unbalanced);
            payloads--;
            owner = ownerRetired && payloads == 0 && pending == 0 ? table : null;
            if (!registered && payloads == 0) release = current;
        }
        owner?.TryRetireEmpty527(this);
        release?.Dispose();
    }

    internal bool MarkImageRetired529(ModuleCodeImage image)
    {
        lock (gate)
        {
            if (!ReferenceEquals(current.Image527.Image, image)) return false;
            ownerRetired = true;

            return true;
        }
    }

    private (NativeResourceCallbackVersion Version, NifResourceImagePin? Pin) CaptureCallback529()
    {
        NativeResourceTypeTable? owner = table;
        owner?.EnterRead527();
        try
        {
            lock (gate)
            {
                NativeResourceCallbackVersion version = current;

                return (version, version.RetainCallback529());
            }
        }
        finally
        {
            owner?.LeaveRead527();
        }
    }

    internal void Destroy524(nint payload)
    {
        var selected = CaptureCallback529();
        using var invocation = selected.Pin;
        selected.Version.Image527.InvokeDestructor524(selected.Version.Callbacks527.Destructor, payload);
    }

    internal unsafe bool DynamicCall527(NifNativeCallEnvironment env, nint payload, nint data)
    {
        var selected = CaptureCallback529();
        using var invocation = selected.Pin;
        nint function = selected.Version.Callbacks527.DynamicCall;
        if (function == 0) return false;
        ((delegate* unmanaged[Cdecl]<nint, nint, nint, void>)function)(env.Pointer, payload, data);

        return true;
    }

    public void Dispose()
    {
        NativeResourceCallbackVersion release;
        lock (gate)
        {
            if (payloads != 0 || pending != 0) throw new InvalidOperationException(NativeResourceLifetimeNames.Unbalanced);
            release = current;
            if (handle.IsAllocated)
            {
                NativeResourceTypes.Forget527(this);
                handle.Free();
            }
        }
        release.Dispose();
    }
}
