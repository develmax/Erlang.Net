namespace Erlang;

internal static class NativeResourceLifetimeNames
{
    internal const int PreparedMicrostate989 = 0;
    internal const int QueuedMicrostate989 = 1;
    internal const int RunningMicrostate989 = 2;
    internal const int CompletedMicrostate989 = 3;
    internal const int AuxiliaryMicrostateIdentity989 = 1;

    internal const string ImageUnavailable = "Native resource callback image is not available for a physical pin.";
    internal const string Closed = "Native resource domain is closing.";
    internal const string Retired = "Native resource payload has retired.";
    internal const string Unbalanced = "Native resource reference release is unbalanced.";
    internal const string UnsupportedCallbacks = "Resource stop/down/dynamic callbacks require an admitted implementation.";
    internal const string UnsupportedTakeover = "Resource takeover requires a load-transaction callback handoff.";
    internal const string GuestRootsRequired = "Native resource terms require actual guest roots in this profile.";
    internal const string HostLeaseRequired = "Native resource host escape requires an explicit native host scope.";
    internal const string Worker = "Erlang native resource destructor524";
    internal const string Foreign = "Native resource belongs to another logical runtime.";
    internal const string MagicBinaryMetadata = "Native resource binary orig_size requires its source-exact physical magic-binary metadata prefix.";
    internal const string CompressedStorage = "Native resource values require explicit compressed-ETS sidecar support.";
}
