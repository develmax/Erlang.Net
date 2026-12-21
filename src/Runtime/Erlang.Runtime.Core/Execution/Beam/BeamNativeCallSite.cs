namespace Erlang;

internal sealed record BeamNativeCallSite(ErlangExecutionFrame Frame, object Entry, object Return);
