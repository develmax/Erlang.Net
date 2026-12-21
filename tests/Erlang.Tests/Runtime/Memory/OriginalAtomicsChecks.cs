namespace Erlang.Tests;

// Synthetic finite comparator controls, never an original golden.
internal static class OriginalAtomicsChecks
{
    internal static Task AliasDomainAndStackRefusal()
    {
        ReferenceTerm a = new(OriginalAtomicsIdentityNames.LocalNode, OriginalAtomicsSyntheticNames.SourceWords);
        ReferenceTerm b = new(OriginalAtomicsIdentityNames.LocalNode, OriginalAtomicsSyntheticNames.TargetWords);
        ReferenceTerm c = new(OriginalAtomicsIdentityNames.LocalNode, OriginalAtomicsSyntheticNames.AlternateWords);
        byte[] source = Encode(Build(a));
        byte[] target = Encode(Build(b));
        var pair = OriginalAtomicsIdentity.Compare(source, target);
        Require(pair.Passed && pair.OriginalOccurrences == OriginalAtomicsIdentityNames.ExpectedOwnOccurrences && pair.ManagedOccurrences == OriginalAtomicsIdentityNames.ExpectedOwnOccurrences);
        Require(!OriginalAtomicsIdentity.Compare(source, Encode(Build(b, alias: c))).Passed);
        Require(!OriginalAtomicsIdentity.Compare(source, Encode(Build(new ReferenceTerm(OriginalAtomicsSyntheticNames.ForeignNode, b.Words)))).Passed);
        Require(!OriginalAtomicsIdentity.Compare(
            source,
            Encode(Build(new ReferenceTerm(OriginalAtomicsIdentityNames.LocalNode, b.Words, OriginalAtomicsSyntheticNames.ForeignCreation)))
        ).Passed);
        Require(!OriginalAtomicsIdentity.Compare(
            source,
            Encode(Build(new ReferenceTerm(OriginalAtomicsIdentityNames.LocalNode, OriginalAtomicsSyntheticNames.AliasMarkedWords)))
        ).Passed);
        Require(!OriginalAtomicsIdentity.Compare(source, Encode(Build(b, tail: OriginalAtomicsSyntheticNames.ChangedStack))).Passed);
        Require(!OriginalAtomicsIdentity.Compare(Encode(Build(a, opaque: true)), Encode(Build(b, opaque: true))).Passed);
        Require(!OriginalAtomicsIdentity.SameBinding(pair, OriginalAtomicsIdentity.Compare(source, Encode(Build(c)))));

        return Task.CompletedTask;
    }

    private static byte[] Encode(Term value) => ExternalTermFormat.Encode(value);

    private static Term Build(
        ReferenceTerm reference,
        ReferenceTerm? alias = null,
        string tail = OriginalAtomicsSyntheticNames.SameStack,
        bool opaque = false
    )
    {
        string[] names = [OriginalAtomicsCaseNames.GetIndexZero, OriginalAtomicsCaseNames.PutIndexPastEnd, OriginalAtomicsCaseNames.AddWrongIncrement, OriginalAtomicsCaseNames.AddGetWrongIndex, OriginalAtomicsCaseNames.ExchangeWrongValue, OriginalAtomicsCaseNames.CompareWrongValue, OriginalAtomicsCaseNames.InfoWrongReference];
        string[] functions = [OriginalAtomicsChildNames.Get, OriginalAtomicsChildNames.Put, OriginalAtomicsChildNames.Add, OriginalAtomicsChildNames.AddGet, OriginalAtomicsChildNames.Exchange, OriginalAtomicsChildNames.CompareExchange, OriginalAtomicsChildNames.Info];
        Term[][] extras = [[Term.I(OriginalAtomicsIdentityNames.InvalidZeroIndex)],[Term.I(OriginalAtomicsIdentityNames.PastEndIndex),Term.I(OriginalAtomicsIdentityNames.ZeroReplacement)],[Term.I(OriginalAtomicsIdentityNames.ValidIndex),Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom)],
            [Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom),Term.I(OriginalAtomicsIdentityNames.ZeroReplacement)],[Term.I(OriginalAtomicsIdentityNames.ValidIndex),Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom)],[Term.I(OriginalAtomicsIdentityNames.ValidIndex),Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom),Term.I(OriginalAtomicsIdentityNames.ZeroReplacement)],[]];
        var errors = new List<Term>();
        for (int i = 0; i < OriginalAtomicsIdentityNames.ExpectedNativeErrors; i++)
        {
            Term first = i == OriginalAtomicsIdentityNames.InfoCaseIndex ? Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom) : i == OriginalAtomicsSyntheticNames.AliasFailureCaseIndex && alias is not null ? alias : reference;
            Term args = Cons.From(new[] { first }.Concat(extras[i]));
            Term frame = Term.Tuple(
                Term.A(OriginalAtomicsChildNames.Atomics),
                Term.A(functions[i]),
                args,
                Term.List(Term.Tuple(
                    Term.A(OriginalAtomicsIdentityNames.ErrorInfo),
                    new MapTerm(new[] { new KeyValuePair<Term, Term>(Term.A(OriginalAtomicsIdentityNames.ErrorInfoModuleKey), Term.A(OriginalAtomicsIdentityNames.ErrorInfoModule)) })
                ))
            );
            Term stack = Term.List(
                frame,
                Term.Tuple(
                    Term.A(tail),
                    Term.A(OriginalAtomicsIdentityNames.WorkerFunction),
                    Term.I(OriginalAtomicsIdentityNames.WorkerArity),
                    Nil.Value
                )
            );
            errors.Add(Term.Tuple(
                Term.A(names[i]),
                Term.Tuple(
                    Term.A(OriginalAtomicsCaseNames.Raised),
                    Term.A(ErlangExceptionClasses.Error),
                    Term.A(ErlangErrorReasons.BadArgument),
                    stack
                )
            ));
        }
        Term fields = Term.List(
            Term.Tuple(Term.A(OriginalAtomicsCaseNames.NativeErrors), Cons.From(errors)),
            Term.Tuple(Term.A(OriginalAtomicsIdentityNames.OpaqueBytes), opaque ? new BitString(Encode(reference)) : Nil.Value)
        );

        return Term.Tuple(Term.Tuple(Term.A(OriginalAtomicsCaseNames.Returned), fields), Term.A(OriginalAtomicsCaseNames.Normal));
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidDataException(OriginalAtomicsSyntheticNames.Failure);
    }
}
