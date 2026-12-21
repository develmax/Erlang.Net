namespace Erlang;

internal sealed class ProcessOwnedTermNode(
    ProcessOwnedTermKind kind,
    nint pointer,
    int length,
    long bytes
)
{
    internal ProcessOwnedTermKind Kind { get; } = kind;
    internal nint Pointer { get; } = pointer;
    internal int Length { get; } = length;
    internal long Bytes { get; } = bytes;
}
