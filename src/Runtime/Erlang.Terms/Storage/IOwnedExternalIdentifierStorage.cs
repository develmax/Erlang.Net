namespace Erlang;

internal interface IOwnedExternalIdentifierStorage : IOwnedTermSequence
{
    LocalNodeSnapshot ReadExternalIdentity();

    ulong ReadExternalId();

    IReadOnlyList<uint> ReadExternalReferenceWords();
}
