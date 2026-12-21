namespace Erlang;

internal sealed partial class NativeResourceLoadTransaction
{
    internal NifNativeBindingTransition PrepareBindings544(
        ProcessRuntime runtime,
        NifImageBindingReservation pending,
        NifPreparedImageBindings prepared,
        NifNativeLibraryOwner candidate
    ) => image.Image.NifBindings.PrepareNativeTransition544(
        runtime,
        pending,
        prepared,
        candidate,
        table,
        authority
    );
}
