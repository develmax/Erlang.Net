using System.Runtime.InteropServices;
namespace Erlang;

// One capability per ACTUAL ELF bridge namespace / logical VM. No first-target
// owner inference, native-worker TLS propagation, or fabricated language env.
internal sealed unsafe class NifNativeLinuxMutex
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint CreateCallback(byte* name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void VoidCallback(nint pointer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int TryCallback(nint pointer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint NameCallback(nint pointer);

    private readonly object gate = new();
    private readonly NifNativeAllocationDomain arena;
    private readonly CreateCallback create;
    private readonly VoidCallback destroy, acquire, release;
    private readonly TryCallback attempt;
    private readonly NameCallback name;
    private NifNativeLinuxMutexTable* table;
    private NifNativeAllocationOwner? bridgeOwner;
    private int active;
    private bool stopped;

    internal static NifNativeLinuxMutex? TryBind(NifNativeAllocationDomain arena, nint bridge)
    {
        nint register;
        try
        {
            register = NifNativePlatformLoader.Symbol(bridge, NifNativeLinuxMutexNames.Register);
        }
        catch (InvalidOperationException absent) when (absent.Message == NifNativeDiagnostics.BridgeContract)
        {
            // Old ABI9/496 bridge remains usable for unrelated ordinary NIFs.
            // It has no mutex exports; no successful feature is fabricated.
            return null;
        }

        return new(arena, register);
    }

    private NifNativeLinuxMutex(NifNativeAllocationDomain arena, nint register)
    {
        this.arena = arena;
        create = Create;
        destroy = Destroy;
        acquire = Lock;
        release = Unlock;
        attempt = TryLock;
        name = Name;
        table = (NifNativeLinuxMutexTable*)NativeMemory.Alloc((nuint)sizeof(NifNativeLinuxMutexTable));
        if (table == null) throw new OutOfMemoryException();
        try
        {
            *table = new()
            {
                Version = NifNativeLinuxMutexNames.Version,
                Size = checked((uint)sizeof(NifNativeLinuxMutexTable)),
                Create = Marshal.GetFunctionPointerForDelegate(create),
                Destroy = Marshal.GetFunctionPointerForDelegate(destroy),
                TryLock = Marshal.GetFunctionPointerForDelegate(attempt),
                Lock = Marshal.GetFunctionPointerForDelegate(acquire),
                Unlock = Marshal.GetFunctionPointerForDelegate(release),
                Name = Marshal.GetFunctionPointerForDelegate(name)
            };
            if (table->Size != NifNativeLinuxMutexNames.Size
                || ((delegate* unmanaged[Cdecl]<NifNativeLinuxMutexTable*, int>)register)(table) != 0)
                throw new InvalidOperationException(NifNativeDiagnostics.BridgeContract);
        }
        catch
        {
            NativeMemory.Free(table);
            table = null;
            throw;
        }
    }

    private void Enter()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(stopped, NifNativeLinuxMutexNames.Closed);
            active = checked(active + 1);
        }
    }

    private void Exit()
    {
        lock (gate) active--;
    }

    private NifNativeAllocationOwner? ScopedOwner()
    {
        NifNativeAllocationOwner? owner = NifNativeCallbackScope.TryCurrent528?.Allocations;
        if (owner is not null && !ReferenceEquals(owner.Arena528, arena))
            throw new InvalidOperationException(NifNativeMutexNames.InvalidHandle);

        return owner;
    }

    private NifNativeAllocationOwner WorkerOwner()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(stopped, NifNativeLinuxMutexNames.Closed);
            if (bridgeOwner is not null) return bridgeOwner;
            var candidate = new NifNativeAllocationOwner();
            try
            {
                candidate.JoinDomain(arena);
                candidate.AttachImage528();
                candidate.RegisterWindow434(NifNativeLinuxMutexNames.Window);
                bridgeOwner = candidate;

                return candidate;
            }
            catch (Exception primary)
            {
                try
                {
                    candidate.ImageClosed528();
                }
                catch (Exception cleanup)
                {
                    throw new AggregateException(primary, cleanup);
                }
                throw;
            }
        }
    }

    private NifNativeMutex Resolve(nint pointer)
    {
        NifNativeAllocationOwner? scoped = ScopedOwner();
        NifNativeMutex mutex = NifNativeAllocationOwner.ResolveMutex795(pointer, scoped);
        if (!ReferenceEquals(mutex.Owner.Arena528, arena))
            throw new InvalidOperationException(NifNativeMutexNames.InvalidHandle);

        return mutex;
    }

    private nint Create(byte* value)
    {
        bool entered = false;
        try
        {
            Enter();
            entered = true;

            return (ScopedOwner() ?? WorkerOwner()).CreateMutex795(value);
        }
        catch (OutOfMemoryException)
        {
            return 0;
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return 0;
        }
        finally
        {
            if (entered) Exit();
        }
    }

    private void Destroy(nint pointer)
    {
        bool entered = false;
        try
        {
            Enter();
            entered = true;
            NifNativeMutex mutex = Resolve(pointer);
            NifNativeAllocationOwner.DestroyMutex795(pointer, mutex.Owner);
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);
        }
        finally
        {
            if (entered) Exit();
        }
    }

    private int TryLock(nint pointer)
    {
        bool entered = false;
        try
        {
            Enter();
            entered = true;

            return Resolve(pointer).TryLock();
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return NifNativeMutexNames.Invalid;
        }
        finally
        {
            if (entered) Exit();
        }
    }

    private void Lock(nint pointer)
    {
        bool entered = false;
        try
        {
            Enter();
            entered = true;
            Resolve(pointer).Lock();
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);
        }
        finally
        {
            if (entered) Exit();
        }
    }

    private void Unlock(nint pointer)
    {
        bool entered = false;
        try
        {
            Enter();
            entered = true;
            Resolve(pointer).Unlock();
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);
        }
        finally
        {
            if (entered) Exit();
        }
    }

    private nint Name(nint pointer)
    {
        bool entered = false;
        try
        {
            Enter();
            entered = true;

            return pointer == 0 ? 0 : Resolve(pointer).Name;
        }
        catch (Exception error)
        {
            NifNativeCallbackScope.Fail(error);

            return 0;
        }
        finally
        {
            if (entered) Exit();
        }
    }

    // Do not wait under namespace/owner gates or free callbacks in flight.
    // Legitimate NIF workers are fenced by active native body / actual unload
    // join, not a pretend thread-completion/TLS claim.
    internal void PrepareClose795()
    {
        lock (gate)
        {
            if (active != 0) throw new InvalidOperationException(NifNativeLinuxMutexNames.Active);
            stopped = true;
        }
    }

    // The process-global bridge still holds the callback table. Retire only
    // runtime-owned allocations after native image shutdown has joined workers.
    internal void RetirePortableWorkerOwner795()
    {
        PrepareClose795();
        lock (gate)
        {
            bridgeOwner?.ImageClosed528();
            bridgeOwner = null;
        }
    }

    // Called ONLY AFTER the owning ELF bridge handle physically closed.
    internal void ImageClosed795()
    {
        lock (gate)
        {
            if (!stopped || active != 0) throw new InvalidOperationException(NifNativeLinuxMutexNames.Active);
            if (table == null) return;
            try
            {
                bridgeOwner?.ImageClosed528();
            }
            finally
            {
                NativeMemory.Free(table);
                table = null;
            }
            GC.KeepAlive(create);
            GC.KeepAlive(destroy);
            GC.KeepAlive(acquire);
            GC.KeepAlive(release);
            GC.KeepAlive(attempt);
            GC.KeepAlive(name);
        }
    }
}
