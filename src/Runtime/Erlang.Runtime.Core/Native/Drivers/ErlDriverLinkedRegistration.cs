namespace Erlang;

internal sealed record ErlDriverLinkedRegistration(
    ErlDriverLinkedEntryRequest Entry,
    ErlDriverLinkedScope Scope
);
