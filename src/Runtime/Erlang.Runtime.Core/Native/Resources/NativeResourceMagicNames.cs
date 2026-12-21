namespace Erlang;

internal static class NativeResourceMagicNames
{
    internal const string PhysicalProfile = "Native resource magic headers require the admitted little-endian native-word release profile.";
    internal const string LoadPhase = "Native resource publication requires a completed actual loading callback.";
    internal const string AllocateDuringLoad = "Native resource allocation is not admitted during load or upgrade.";
    internal const string MonitorStorage = "Resource down callbacks require the actual monitor-storage substrate.";
    internal const string BadMagic = "Native resource magic destructor dispatch did not identify its admitted allocation.";
    internal const string BadType = "Native resource type token is not admitted by this runtime.";
    internal const string NullOutput = "Native resource callback output pointer is null.";
    internal const string NullData = "Nonempty native resource binary requires a data pointer.";
}
