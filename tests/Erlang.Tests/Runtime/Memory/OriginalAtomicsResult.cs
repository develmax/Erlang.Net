namespace Erlang.Tests;

internal sealed record OriginalAtomicsResult(
    bool Passed,
    int OriginalOccurrences,
    int ManagedOccurrences,
    OriginalAtomicsRole? OriginalRole,
    OriginalAtomicsRole? ManagedRole,
    string? Failure
);
