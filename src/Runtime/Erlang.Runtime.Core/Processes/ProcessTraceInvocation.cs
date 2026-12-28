namespace Erlang;

internal sealed record ProcessTraceInvocation(Term Mfa, bool ReturnTrace, bool ExceptionTrace)
{
    internal IReadOnlyList<ProcessTraceChildInvocation>? Children425 { get; init; }
    internal bool NeedsCompletion => ReturnTrace || ExceptionTrace ||
        Children425?.Any(child => child.Invocation.NeedsCompletion) == true;
}
