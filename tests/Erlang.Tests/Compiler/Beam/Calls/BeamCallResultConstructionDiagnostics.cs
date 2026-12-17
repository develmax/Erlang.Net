namespace Erlang.Tests;

internal static class BeamCallResultConstructionDiagnostics
{
    internal const string StoreOrderMismatch =
        "A call result did not survive tuple construction in X0 through its final store in Y0.";

    internal const string NullaryArgumentOrderMismatch =
        "A saved call result was not kept in X0 while preparing a nullary argument.";
}
