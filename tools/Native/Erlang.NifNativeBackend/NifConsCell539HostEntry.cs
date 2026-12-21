namespace Erlang.NifNativeBackend;

public static class NifConsCell539HostEntry
{
    public static Task ShapeAndAbi() => NifNativeBinaryHostChecks.Run(NifConsCellHostChecks.ShapeAndAbi);

    public static Task PendingHeadAndImproperTail() => NifNativeBinaryHostChecks.Run(NifConsCellHostChecks.PendingHeadAndImproperTail);

    public static Task InvalidOwnersAndThreads() => NifNativeBinaryHostChecks.Run(NifConsCellHostChecks.InvalidOwnersAndThreads);
}
