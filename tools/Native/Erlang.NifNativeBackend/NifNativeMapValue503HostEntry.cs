namespace Erlang.NifNativeBackend;

public static class NifNativeMapValue503HostEntry
{
    public static Task ShapeAndOutput() => NifNativeBinaryHostChecks.Run(NifNativeMapValueHostChecks.ShapeAndOutput);

    public static Task OwnersAndHints() => NifNativeBinaryHostChecks.Run(NifNativeMapValueHostChecks.OwnersAndHints);

    public static Task PendingKeys() => NifNativeBinaryHostChecks.Run(NifNativeMapValueHostChecks.PendingKeys);

    public static Task InvalidOwnersAndThreads() => NifNativeBinaryHostChecks.Run(NifNativeMapValueHostChecks.InvalidOwnersAndThreads);
}
