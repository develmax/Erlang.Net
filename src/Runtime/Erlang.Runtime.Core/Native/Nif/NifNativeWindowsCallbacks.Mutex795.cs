namespace Erlang;

internal sealed unsafe partial class NifNativeWindowsCallbacks
{
    private NifNativeBoundMutex? boundMutex795;

    internal void BindMutexes795(NifNativeAllocationOwner owner)
    {
        if (pointer == 0 || boundMutex795 is not null)
            throw new InvalidOperationException(NifNativeMutexNames.InvalidHandle);
        boundMutex795 = new(owner);
        var slots = (nint*)pointer;
        slots[NifNativeMutexNames.CreateSlot] = boundMutex795.CreatePointer;
        slots[NifNativeMutexNames.DestroySlot] = (nint)(delegate* unmanaged[Cdecl]<nint, void>)&NifNativeMutexCallbacks.Destroy;
        slots[NifNativeMutexNames.TryLockSlot] = (nint)(delegate* unmanaged[Cdecl]<nint, int>)&NifNativeMutexCallbacks.TryLock;
        slots[NifNativeMutexNames.LockSlot] = (nint)(delegate* unmanaged[Cdecl]<nint, void>)&NifNativeMutexCallbacks.Lock;
        slots[NifNativeMutexNames.UnlockSlot] = (nint)(delegate* unmanaged[Cdecl]<nint, void>)&NifNativeMutexCallbacks.Unlock;
        slots[NifNativeMutexNames.NameSlot] = (nint)(delegate* unmanaged[Cdecl]<nint, nint>)&NifNativeMutexCallbacks.Name;
    }
}
