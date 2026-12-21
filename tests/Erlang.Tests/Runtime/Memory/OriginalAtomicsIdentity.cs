namespace Erlang.Tests;

// Finite protocol law only: the six native_errors.Ref argument occurrences.
// No ETF is rewritten, re-encoded, sorted or stripped by this comparator.
internal static class OriginalAtomicsIdentity
{
    internal static OriginalAtomicsResult Compare(byte[] original, byte[] managed)
    {
        try
        {
            ReferenceTerm source = Role(ExternalTermFormat.Decode(original));
            ReferenceTerm target = Role(ExternalTermFormat.Decode(managed));
            var a = new OriginalAtomicsWire(original, source).Read();
            var b = new OriginalAtomicsWire(managed, target).Read();
            Require(a.Count == OriginalAtomicsIdentityNames.ExpectedOwnOccurrences && b.Count == OriginalAtomicsIdentityNames.ExpectedOwnOccurrences);
            int ax = 0, bx = 0;
            for (int i = 0; i < a.Count; i++)
            {
                Require(original.AsSpan(ax, a[i] - ax).SequenceEqual(managed.AsSpan(bx, b[i] - bx)));
                ax = a[i] + OriginalAtomicsWireNames.OpaqueReferenceBytes;
                bx = b[i] + OriginalAtomicsWireNames.OpaqueReferenceBytes;
            }
            Require(original.AsSpan(ax).SequenceEqual(managed.AsSpan(bx)));

            return new(
                true,
                a.Count,
                b.Count,
                Describe(source),
                Describe(target),
                null
            );
        }
        catch (Exception error)
        {
            return new(
                false,
                0,
                0,
                null,
                null,
                error.ToString()
            );
        }
    }

    internal static bool SameBinding(OriginalAtomicsResult a, OriginalAtomicsResult b)
        => a.Passed && b.Passed && Same(a.OriginalRole, b.OriginalRole) && Same(a.ManagedRole, b.ManagedRole);

    private static bool Same(OriginalAtomicsRole? a, OriginalAtomicsRole? b)
        => a is not null && b is not null && a.Node == b.Node && a.Creation == b.Creation && a.Words.SequenceEqual(b.Words);

    private static OriginalAtomicsRole Describe(ReferenceTerm r) => new(r.Node, r.Creation, r.Words.ToArray());

    private static ReferenceTerm Role(Term term)
    {
        Require(term is TupleTerm { Items.Count: 2 });
        var outer = (TupleTerm)term;
        Require(outer.Items[1].Equals(Term.A(OriginalAtomicsCaseNames.Normal)) && outer.Items[0] is TupleTerm { Items.Count: 2 });
        var result = (TupleTerm)outer.Items[0];
        Require(result.Items[0].Equals(Term.A(OriginalAtomicsCaseNames.Returned)));
        var fields = Cons.Items(result.Items[1]).OfType<TupleTerm>().Where(f => f.Items.Count == 2 && f.Items[0].Equals(Term.A(OriginalAtomicsCaseNames.NativeErrors))).ToArray();
        Require(fields.Length == 1);
        var errors = Cons.Items(fields[0].Items[1]).ToArray();
        Require(errors.Length == OriginalAtomicsIdentityNames.ExpectedNativeErrors);
        string[] names = [OriginalAtomicsCaseNames.GetIndexZero, OriginalAtomicsCaseNames.PutIndexPastEnd, OriginalAtomicsCaseNames.AddWrongIncrement, OriginalAtomicsCaseNames.AddGetWrongIndex, OriginalAtomicsCaseNames.ExchangeWrongValue, OriginalAtomicsCaseNames.CompareWrongValue];
        string[] functions = [OriginalAtomicsChildNames.Get, OriginalAtomicsChildNames.Put, OriginalAtomicsChildNames.Add, OriginalAtomicsChildNames.AddGet, OriginalAtomicsChildNames.Exchange, OriginalAtomicsChildNames.CompareExchange];
        Term[][] extras = [[Term.I(OriginalAtomicsIdentityNames.InvalidZeroIndex)],[Term.I(OriginalAtomicsIdentityNames.PastEndIndex),Term.I(OriginalAtomicsIdentityNames.ZeroReplacement)],[Term.I(OriginalAtomicsIdentityNames.ValidIndex),Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom)],
            [Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom),Term.I(OriginalAtomicsIdentityNames.ZeroReplacement)],[Term.I(OriginalAtomicsIdentityNames.ValidIndex),Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom)],[Term.I(OriginalAtomicsIdentityNames.ValidIndex),Term.A(OriginalAtomicsIdentityNames.BadArgumentAtom),Term.I(OriginalAtomicsIdentityNames.ZeroReplacement)]];
        ReferenceTerm? role = null;
        for (int i = 0; i < OriginalAtomicsIdentityNames.ExpectedOwnOccurrences; i++)
        {
            Require(errors[i] is TupleTerm { Items.Count: 2 });
            var entry = (TupleTerm)errors[i];
            Require(entry.Items[0].Equals(Term.A(names[i])) && entry.Items[1] is TupleTerm { Items.Count: 4 });
            var outcome = (TupleTerm)entry.Items[1];
            Require(outcome.Items[0].Equals(Term.A(OriginalAtomicsCaseNames.Raised)) && outcome.Items[1].Equals(Term.A(ErlangExceptionClasses.Error))
                && outcome.Items[2].Equals(Term.A(ErlangErrorReasons.BadArgument)) && outcome.Items[3] is Cons);
            var stack = (Cons)outcome.Items[3];
            Require(stack.Head is TupleTerm { Items.Count: 4 });
            var frame = (TupleTerm)stack.Head;
            Require(frame.Items[0].Equals(Term.A(OriginalAtomicsChildNames.Atomics)) && frame.Items[1].Equals(Term.A(functions[i])));
            var args = Cons.Items(frame.Items[2]).ToArray();
            Require(args.Length == extras[i].Length + 1 && args[0] is ReferenceTerm);
            var current = (ReferenceTerm)args[0];
            ValidateDescriptor(current);
            for (int j = 0; j < extras[i].Length; j++) Require(args[j + 1].Equals(extras[i][j]));
            role ??= current;
            Require(Same(Describe(role), Describe(current)));
        }

        return role!;
    }

    internal static void ValidateDescriptor(ReferenceTerm reference)
    {
        // This job is launched without distribution; NEWER_REFERENCE_EXT emits
        // the actual local three-word magic identity in that own-VM domain.
        Require(reference.Node == OriginalAtomicsIdentityNames.LocalNode && reference.Creation == OriginalAtomicsIdentityNames.LocalCreation && reference.Words.Count == OriginalAtomicsIdentityNames.RoleWordCount
            && reference.Words[0] <= OriginalAtomicsIdentityNames.FirstWordMask && (reference.Words[1] & OriginalAtomicsIdentityNames.MagicMarker) != 0 && (reference.Words[1] & OriginalAtomicsIdentityNames.PidMarker) == 0);
    }

    internal static void Require(bool value)
    {
        if (!value) throw new InvalidDataException(OriginalAtomicsIdentityNames.Failure);
    }
}
