namespace Erlang;

internal static unsafe class NifNativeOptionalRegistration
{
    internal static void InstallWindows(nint* slots)
    {
        slots[NifNativeOptionalNames.DlopenSlot] = (nint)(delegate* unmanaged[Cdecl]<byte*, nint, nint, nint>)&NifNativeOptionalCallbacks.Open;
        slots[NifNativeOptionalNames.DlsymSlot] = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, nint, nint, nint>)&NifNativeOptionalCallbacks.Symbol;
        // Windows x64 passes the same first two integer arguments for variadic
        // set_option; this rejecting entry never reads any optional argument.
        nint native = OperatingSystem.IsWindows() ? NifWindowsVariadic.SetOption : 0;
        slots[NifNativeOptionalNames.SetOptionSlot] = native != 0 ? native
            : (nint)(delegate* unmanaged[Cdecl]<nint, int, int>)&NifNativeOptionalCallbacks.SetOption;
    }
}
