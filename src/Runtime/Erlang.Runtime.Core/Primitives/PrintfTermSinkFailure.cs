namespace Erlang;

internal sealed class PrintfTermSinkFailure(int result) : Exception
{
    internal int Result { get; } = result;
}
