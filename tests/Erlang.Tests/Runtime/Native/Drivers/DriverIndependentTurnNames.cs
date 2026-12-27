namespace Erlang.Tests;

internal static class DriverIndependentTurnNames
{
    internal const string Test = "runtime/library455/independent-driver-turn-uses-free-normal-lane";
    internal const string Progress = "runtime/library455/queued-driver-turn-moves-to-newly-free-lane";
    internal const string Failure = "The independent callback must run on the released lane";
    internal const int Lanes = 2;
    internal const string Acquire = "AcquireDriverDispatcher422";
    internal const string Dispatch = "DispatchDriverPort422";
    internal const string Permit = "Erlang.DriverPortDispatchPermit";
    internal const string Require = "Require";
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);
}
