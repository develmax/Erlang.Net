namespace Erlang;

internal sealed class ProcessOwnedWordLimit(long reserved, int requested, long maximum)
    : Exception(ProcessOwnedWordNames.Limit)
{
    internal long ReservedWords { get; } = reserved;
    internal int RequestedWords { get; } = requested;
    internal long MaximumWords { get; } = maximum;
}
