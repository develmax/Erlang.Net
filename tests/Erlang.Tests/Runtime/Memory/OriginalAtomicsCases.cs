namespace Erlang.Tests;

internal static class OriginalAtomicsCases
{
    internal static bool HasSuccessfulCases(Term term)
    {
        if (term is not TupleTerm { Items.Count: 2 } outer || !outer.Items[1].Equals(Term.A(OriginalAtomicsCaseNames.Normal))
            || outer.Items[0] is not TupleTerm { Items.Count: 2 } result || !result.Items[0].Equals(Term.A(OriginalAtomicsCaseNames.Returned))) return false;
        var fields = new Dictionary<string, Term>(StringComparer.Ordinal);
        Term remaining = result.Items[1];
        while (remaining is Cons c)
        {
            if (c.Head is not TupleTerm { Items.Count: 2 } f || f.Items[0] is not Atom a || !fields.TryAdd(a.Name, f.Items[1])) return false;
            remaining = c.Tail;
        }
        if (remaining is not Nil || !fields.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(
            new[] { OriginalAtomicsCaseNames.WordSize, OriginalAtomicsCaseNames.AtomicsAllSeven, OriginalAtomicsCaseNames.ConstructorErrors, OriginalAtomicsCaseNames.NativeErrors, OriginalAtomicsCaseNames.CountersDefaultAndAtomics })) return false;
        var all = Cons.Items(fields[OriginalAtomicsCaseNames.AtomicsAllSeven]).ToArray();
        if (all.Length != OriginalAtomicsCaseNames.ExpectedAtomicsRows) return false;
        var identities = new HashSet<(System.Numerics.BigInteger, string)>();
        foreach (var item in all)
        {
            if (item is not TupleTerm { Items.Count: 3 } row || row.Items[0] is not Integer n || row.Items[1] is not Atom signed
                || !OriginalAtomicsCaseNames.ValidLengths.Any(x => n.Value == x) || signed.Name is not (ErlangBooleanAtoms.True or ErlangBooleanAtoms.False)
                || !identities.Add((n.Value, signed.Name)) || !Returned(row.Items[2])) return false;
        }
        var counters = Cons.Items(fields[OriginalAtomicsCaseNames.CountersDefaultAndAtomics]).ToArray();
        if (counters.Length != OriginalAtomicsCaseNames.DefaultAndAtomicsRows || counters[0] is not TupleTerm { Items.Count: 2 } first || first.Items[0] is not Nil || !Returned(first.Items[1])
            || counters[1] is not TupleTerm { Items.Count: 2 } second || !second.Items[0].Equals(Term.List(Term.A(OriginalAtomicsCaseNames.AtomicsOption))) || !Returned(second.Items[1])) return false;

        return Raised(
            fields[OriginalAtomicsCaseNames.ConstructorErrors],
            new[] { OriginalAtomicsCaseNames.Zero, OriginalAtomicsCaseNames.Negative, OriginalAtomicsCaseNames.WrongSize, OriginalAtomicsCaseNames.WrongOptions, OriginalAtomicsCaseNames.ImproperOptions, OriginalAtomicsCaseNames.WrongSigned, OriginalAtomicsCaseNames.UnknownOption }
        )
            && Raised(
                fields[OriginalAtomicsCaseNames.NativeErrors],
                new[] { OriginalAtomicsCaseNames.GetIndexZero, OriginalAtomicsCaseNames.PutIndexPastEnd, OriginalAtomicsCaseNames.AddWrongIncrement, OriginalAtomicsCaseNames.AddGetWrongIndex, OriginalAtomicsCaseNames.ExchangeWrongValue, OriginalAtomicsCaseNames.CompareWrongValue, OriginalAtomicsCaseNames.InfoWrongReference }
            );
    }

    private static bool Returned(Term term) => term is TupleTerm { Items.Count: 2 } t && t.Items[0].Equals(Term.A(OriginalAtomicsCaseNames.Returned));

    private static bool Raised(Term term, string[] expected)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Term remaining = term;
        while (remaining is Cons c)
        {
            if (c.Head is not TupleTerm { Items.Count: 2 } row || row.Items[0] is not Atom a || !seen.Add(a.Name)
                || row.Items[1] is not TupleTerm { Items.Count: 4 } outcome || !outcome.Items[0].Equals(Term.A(OriginalAtomicsCaseNames.Raised))
                || outcome.Items[3] is not Cons) return false;
            remaining = c.Tail;
        }

        return remaining is Nil && seen.SetEquals(expected);
    }
}
