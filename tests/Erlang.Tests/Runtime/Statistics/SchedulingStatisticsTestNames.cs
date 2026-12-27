namespace Erlang.Tests;

internal static class SchedulingStatisticsTestNames
{
    private const string Prefix = "runtime/scheduling-statistics/";
    internal const string Actions = Prefix + "flag-actions-and-destructive-window";
    internal const string Priorities = Prefix + "priority-and-physical-migration";
    internal const string Lifetime = Prefix + "vm-lifetime-and-racing-window-reads";
    internal const string Ports = Prefix + "port-turns-only";
    internal const string QueuedPorts = Prefix + "registered-port-queued-and-active";
    internal const string DriverControls = Prefix + "driver-control-and-auxiliary-excluded";
    internal const string Failed = "Scheduling statistics invariant failed";
    internal const int Lanes = 2;
    internal const int PortTurns = 8;
}
