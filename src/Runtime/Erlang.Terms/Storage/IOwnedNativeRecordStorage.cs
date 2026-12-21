namespace Erlang;

internal interface IOwnedNativeRecordStorage : IOwnedTermSequence
{
    TupleTerm ReadRecordDefinition();

    Atom ReadRecordModule();

    Atom ReadRecordName();

    bool ReadRecordExported();

    IReadOnlyList<Atom> ReadRecordFieldNames();

    IReadOnlyList<Term> ReadRecordValues();
}
