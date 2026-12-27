namespace Erlang;

internal static class RuntimeStatisticsParameters
{
    public const int WallMillisecondsPerSecond = 1000;
    public const int GarbageCollectionReserved = 0;
    public const long UserCpuTicksPerMillisecond = TimeSpan.TicksPerMillisecond;
    internal const int PortSchedulingSlot = (int)ProcessSchedulingPriority.Maximum + 1;
    internal const int SchedulingSlotCount = PortSchedulingSlot + 1;
}
