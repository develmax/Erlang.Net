namespace Erlang;

internal sealed class EtsMutationFailure(string cause) : Exception
{
    internal string Cause { get; } = cause;
}
