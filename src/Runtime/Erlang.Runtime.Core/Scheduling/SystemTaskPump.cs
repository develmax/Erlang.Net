namespace Erlang;

internal sealed class SystemTaskPump(Func<ValueTask<Term>> body)
{
    internal Func<ValueTask<Term>> Body { get; } = body;
}
