namespace Erlang;

// Offset of one physical occurrence; equal keys and repeated object identities
// remain distinct rows and can carry different values.
internal readonly record struct OwnedMapRow(
    IReadOnlyList<Term> Keys,
    int KeyIndex,
    ProcessTermSequence Values,
    int ValueIndex
)
{
    internal KeyValuePair<Term, Term> Read() => new(Keys[KeyIndex], Values[ValueIndex]);
}
