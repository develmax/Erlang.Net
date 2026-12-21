namespace Erlang;

internal sealed class TraceValidation(string? cause) : Exception
{
    internal string? Cause { get; } = cause;
}
