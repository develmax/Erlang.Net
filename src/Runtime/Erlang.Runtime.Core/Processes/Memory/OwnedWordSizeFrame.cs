namespace Erlang;

internal sealed class OwnedWordSizeFrame(ProcessTermSequence payload)
{
    internal ProcessTermSequence Payload { get; } = payload;
    internal IReadOnlyList<Term> Children { get; init; } = payload;
    internal int Next { get; set; }
    internal ulong Words { get; set; } = checked((ulong)payload.AllocationWords526);
}
