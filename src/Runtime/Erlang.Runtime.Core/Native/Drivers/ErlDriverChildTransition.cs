namespace Erlang;

internal sealed record ErlDriverChildTransition(ulong Attempt, ulong Port, bool Prepared);
