namespace Erlang.Tests;

internal sealed record OriginalCountersResult(
    bool Passed,
    OriginalCountersProfile? OriginalProfile,
    OriginalCountersProfile? ManagedProfile,
    IReadOnlyDictionary<string, OriginalAtomicsRole>? OriginalRoles,
    IReadOnlyDictionary<string, OriginalAtomicsRole>? ManagedRoles,
    IReadOnlyList<string>? OccurrenceRoles,
    string? Failure
);
