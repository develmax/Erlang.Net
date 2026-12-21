namespace Erlang.NifNativeBackend;

public static class NifNativeMapCreation501HostEntry
{
    public static Task CreationAndOwnership() => NifNativeBinaryHostChecks.Run(NifNativeMapCreationHostChecks.CreationAndOwnership);

    public static Task InvalidEnvironments() => NifNativeBinaryHostChecks.Run(NifNativeMapCreationHostChecks.InvalidEnvironments);

    public static Task ThreadAccess() => NifNativeBinaryHostChecks.Run(NifNativeMapCreationHostChecks.ThreadAccess);
}
