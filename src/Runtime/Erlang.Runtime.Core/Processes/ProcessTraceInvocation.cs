namespace Erlang;

internal sealed record ProcessTraceInvocation(Term Mfa, bool ReturnTrace, bool ExceptionTrace)
{
    internal IReadOnlyList<ProcessTraceChildInvocation>? Children425 { get; init; }
}
