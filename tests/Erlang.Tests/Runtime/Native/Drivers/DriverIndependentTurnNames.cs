namespace Erlang.Tests;

internal static class DriverIndependentTurnNames
{
    internal const string Test = "runtime/library455/independent-driver-turn-uses-free-normal-lane";
    internal const string Acquire = "AcquireDriverDispatcher422";
    internal const string Dispatch = "DispatchDriverPort422";
    internal const string Permit = "Erlang.DriverPortDispatchPermit";
    internal const string Require = "Require";
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);
}
