namespace Erlang.Tests;

internal static class BeamAdjacentBifResultDiagnostics
{
    internal const string RootMismatch =
        "An adjacent GC BIF result did not use X0 for its sole read or keep X0 live for a second read.";
}
