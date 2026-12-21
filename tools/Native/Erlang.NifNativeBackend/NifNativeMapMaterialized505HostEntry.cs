namespace Erlang.NifNativeBackend;

public static class NifNativeMapMaterialized505HostEntry
{
    public static Task FlatPhysicalLayoutAndEquality()
        => NifNativeBinaryHostChecks.Run(NifNativeMapMaterializedHostChecks.FlatPhysicalLayoutAndEquality);

    public static Task NativeBufferReleaseAndSavedIndex()
        => NifNativeBinaryHostChecks.Run(NifNativeMapMaterializedHostChecks.NativeBufferReleaseAndSavedIndex);

    public static Task DeepNativeMapEquality()
        => NifNativeBinaryHostChecks.Run(NifNativeMapMaterializedHostChecks.DeepNativeMapEquality);

    public static Task CrossRuntimeAndClosedOwner()
        => NifNativeMapMaterializedHostChecks.CrossRuntimeAndClosedOwner();
}
