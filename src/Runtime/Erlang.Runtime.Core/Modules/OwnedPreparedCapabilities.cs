namespace Erlang;

internal sealed record OwnedPreparedCapabilities(IReadOnlyDictionary<ErlangFunction, OwnedBindingKind> Entries);
