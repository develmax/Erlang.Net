namespace Erlang.Tests;

internal static class BeamClosedBindingDiagnostics
{
    internal const string TailArgumentOrder = "Closed tail arguments did not retain the OTP move order.";
    internal const string ChangedResult = "A closed-binding fixture changed its result or pattern matching.";
}
