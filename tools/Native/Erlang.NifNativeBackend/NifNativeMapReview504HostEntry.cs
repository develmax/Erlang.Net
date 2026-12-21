namespace Erlang.NifNativeBackend;

public static class NifNativeMapReview504HostEntry
{
    public static Task SourceFunUniquePreconditions()
        => NifNativeBinaryHostChecks.Run(NifNativeMapReviewHostChecks.SourceFunUniquePreconditions);

    public static Task StaticLookupAllocations()
        => NifNativeBinaryHostChecks.Run(NifNativeMapReviewHostChecks.StaticLookupAllocations);

    public static Task IndexedStaticLookupMisses()
        => NifNativeBinaryHostChecks.Run(NifNativeMapReviewHostChecks.IndexedStaticLookupMisses);

    public static Task CollisionCmpUsesActualFirstRole()
        => NifNativeBinaryHostChecks.Run(NifNativeMapReviewHostChecks.CollisionCmpUsesActualFirstRole);
}
