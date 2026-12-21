namespace Erlang;

// A control exception publishes its complete term payload in one root update.
// Non-term scope/code lease identities remain the original objects.
internal interface IOwnedControlTransfer
{
    Exception TransferTerms506(Func<Term, Term> publish);
}
