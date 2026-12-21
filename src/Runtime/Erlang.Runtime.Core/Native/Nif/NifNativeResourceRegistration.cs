namespace Erlang;

internal static unsafe class NifNativeResourceRegistration
{
    internal static void InstallWindows527(nint* slots)
    {
        slots[NifNativeResourceLayout.OpenResourceType527] = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, byte*, nint, int, int*, nint>)&NifNativeResourceTypeCallbacks.Open;
        slots[NifNativeResourceLayout.AllocateResource527] = (nint)(delegate* unmanaged[Cdecl]<nint, nuint, nint>)&NifNativeResourceCallbacks.Allocate;
        slots[NifNativeResourceLayout.ReleaseResource527] = (nint)(delegate* unmanaged[Cdecl]<nint, void>)&NifNativeResourceCallbacks.Release;
        slots[NifNativeResourceLayout.MakeResource527] = (nint)(delegate* unmanaged[Cdecl]<nint, nint, nuint>)&NifNativeResourceCallbacks.Make;
        slots[NifNativeResourceLayout.GetResource527] = (nint)(delegate* unmanaged[Cdecl]<nint, nuint, nint, nint*, int>)&NifNativeResourceCallbacks.Get;
        slots[NifNativeResourceLayout.SizeOfResource527] = (nint)(delegate* unmanaged[Cdecl]<nint, nuint>)&NifNativeResourceCallbacks.Size;
        slots[NifNativeResourceLayout.KeepResource527] = (nint)(delegate* unmanaged[Cdecl]<nint, void>)&NifNativeResourceCallbacks.Keep;
        slots[NifNativeResourceLayout.MakeResourceBinary527] = (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, nuint, nuint>)&NifNativeResourceCallbacks.MakeBinary;
        slots[NifNativeResourceLayout.OpenResourceTypeX527] = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, nint, int, int*, nint>)&NifNativeResourceTypeCallbacks.OpenX;
        slots[NifNativeResourceLayout.InitResourceType527] = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, nint, int, int*, nint>)&NifNativeResourceTypeCallbacks.Init;
        slots[NifNativeResourceLayout.DynamicResourceCall527] = (nint)(delegate* unmanaged[Cdecl]<nint, nuint, nuint, nuint, nint, int>)&NifNativeResourceTypeCallbacks.DynamicCall;
    }
}
