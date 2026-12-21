namespace Erlang;

internal sealed class BinarySearchPattern(BinaryProgramBacking backing)
{
    internal BinaryProgramBacking Backing598 { get; } = backing;
    internal string Tag => Backing598.Arena598.Kind598 == BinaryArenaKind.BoyerMoore
        ? BinarySearchNames.SinglePattern : BinarySearchNames.MultiplePatterns;
}
