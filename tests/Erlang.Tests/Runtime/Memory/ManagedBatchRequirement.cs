namespace Erlang.Tests;

internal sealed record ManagedBatchRequirement(
    string Module,
    string Function,
    int Arity,
    string Kind
);
