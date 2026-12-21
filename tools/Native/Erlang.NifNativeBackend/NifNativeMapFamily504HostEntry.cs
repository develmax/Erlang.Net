namespace Erlang.NifNativeBackend;

public static class NifNativeMapFamily504HostEntry
{
    public static Task MutationAndOutput() => NifNativeBinaryHostChecks.Run(NifNativeMapFamilyHostChecks.MutationAndOutput);

    public static Task ArraysAndAliases() => NifNativeBinaryHostChecks.Run(NifNativeMapFamilyHostChecks.ArraysAndAliases);

    public static Task PendingValuesAndReplacement() => NifNativeBinaryHostChecks.Run(NifNativeMapFamilyHostChecks.PendingValuesAndReplacement);

    public static Task CopyBoundariesAndOwnerLifetime() => NifNativeBinaryHostChecks.Run(NifNativeMapFamilyHostChecks.CopyBoundariesAndOwnerLifetime);

    public static Task InvalidOwnersAndThreads() => NifNativeBinaryHostChecks.Run(NifNativeMapFamilyHostChecks.InvalidOwnersAndThreads);
}
