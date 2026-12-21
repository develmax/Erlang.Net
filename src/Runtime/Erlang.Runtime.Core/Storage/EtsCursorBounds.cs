namespace Erlang;

internal sealed class EtsCursorBounds(
    EtsCursorBoundness kind,
    Term? least,
    Term? most,
    IReadOnlyList<Term>? hashKeys
)
{
    internal EtsCursorBoundness Kind { get; } = kind;
    internal Term? Least { get; } = least;
    internal Term? Most { get; } = most;
    internal IReadOnlyList<Term>? HashKeys { get; } = hashKeys;
}
