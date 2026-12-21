namespace Erlang;

internal interface IOwnedTermSequence : IReadOnlyList<Term>
{
    object Owner { get; }
    long Identity { get; }
}
