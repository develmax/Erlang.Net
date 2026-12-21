namespace Erlang.NifNativeBackend;

public static class NifNativeMapIterator504HostEntry
{
    public static Task ShapesAndBoundaries() => NifNativeBinaryHostChecks.Run(NifNativeMapIteratorHostChecks.ShapesAndBoundaries);

    public static Task HintsAndLifetime() => NifNativeBinaryHostChecks.Run(NifNativeMapIteratorHostChecks.HintsAndLifetime);

    public static Task PendingPairs() => NifNativeBinaryHostChecks.Run(NifNativeMapIteratorHostChecks.PendingPairs);

    public static Task ContainmentAndThreads() => NifNativeBinaryHostChecks.Run(NifNativeMapIteratorHostChecks.ContainmentAndThreads);
}
