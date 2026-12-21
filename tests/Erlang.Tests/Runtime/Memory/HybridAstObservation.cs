namespace Erlang.Tests;

internal sealed record HybridAstObservation(
    bool CallbackExecuted,
    bool CallbackReceivedOwnedTuple,
    bool RetainedValueReadableAfterCollection,
    string? ReadFailureType
);
