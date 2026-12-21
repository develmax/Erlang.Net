namespace Erlang.NifNativeBackend;

public static class NifNativeFlatDuplicate505HostEntry
{
    public static Task MaterializedSameReferenceRows()
        => NifNativeBinaryHostChecks.Run(NifNativeFlatDuplicateHostChecks.MaterializedSameReferenceRows);

    public static Task FactoryRowsAndPeerEquality()
        => NifNativeBinaryHostChecks.Run(NifNativeFlatDuplicateHostChecks.FactoryRowsAndPeerEquality);
}
