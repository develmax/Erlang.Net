namespace Erlang;

internal sealed record MapRoutingFallback(MapTerm Map, string Reason, string? ExceptionEvidence);
