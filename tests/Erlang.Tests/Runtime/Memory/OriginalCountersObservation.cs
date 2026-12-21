namespace Erlang.Tests;

internal sealed record OriginalCountersObservation(
    OriginalCountersProfile Profile,
    IReadOnlyDictionary<string, ReferenceTerm> Roles
);
