namespace Erlang;

/// <summary>Controls the relationship between monotonic time and system time in a runtime.</summary>
public enum RuntimeTimeWarpMode
{
    MultiTimeWarp,
    SingleTimeWarp,
    NoTimeWarp
}
