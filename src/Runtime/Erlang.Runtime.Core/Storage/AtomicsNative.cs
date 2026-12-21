namespace Erlang;

internal static class AtomicsNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        if (owner is null || !NativeWordLayout.Supported || module != AtomicsNames.Module
            || !AtomicsNames.Signatures.Contains((function, arity)))
        {
            body = null!;

            return false;
        }
        body = (context, arguments) => ValueTask.FromResult(Invoke(
            owner,
            context,
            function,
            arguments
        ));

        return true;
    }

    private static Term Invoke(
        ProcessRuntime owner,
        ProcessContext context,
        string function,
        IReadOnlyList<Term> arguments
    )
    {
        owner.RequireAtomicsActor413(context);
        using var invocation = owner.AtomicsOwner413.Enter();
        if (arguments[0] is not ReferenceTerm reference) throw new ErlangException(ErlangErrorReasons.BadArgument);
        using var resource = owner.ReferenceResources.AcquireAtomics413(reference);
        if (resource is null) throw new ErlangException(ErlangErrorReasons.BadArgument);
        AtomicsGuestRoot root = resource.Value;
        if (!ReferenceEquals(root.Owner, owner.AtomicsOwner413)) throw new ErlangException(ErlangErrorReasons.BadArgument);
        // PARENT SHARED-ROOT SEAM: validate exact current magic header/mb or
        // admitted host carrier before pointer reads; no name/Entry-only grant.
        context.RequireAtomicsReference586(reference, root);
        using var lease = root.Array.Acquire();
        if (lease is null) throw new ErlangException(ErlangErrorReasons.BadArgument);
        var array = lease.Value;
        if (function == AtomicsNames.Info)
            return new MapTerm(new Dictionary<Term, Term>
            {
                [Term.A(AtomicsNames.Size)] = new Integer(new System.Numerics.BigInteger(array.Length)),
                [Term.A(AtomicsNames.Minimum)] = array.Signed ? Term.I(long.MinValue) : Term.I(0),
                [Term.A(AtomicsNames.Maximum)] = array.Signed ? Term.I(long.MaxValue) : new Integer(new System.Numerics.BigInteger(ulong.MaxValue)),
                [Term.A(AtomicsNames.Memory)] = new Integer(new System.Numerics.BigInteger(array.OriginalSize585))
            });
        ulong index = AtomicsValues.Index(arguments[1], array.Length);
        if (function == AtomicsNames.Get)
            return AtomicsValues.Term(Interlocked.Read(ref array.Cell(index)), array.Signed);
        bool increment = function is AtomicsNames.Add or AtomicsNames.AddGet;
        long value = AtomicsValues.Value(arguments[2], array.Signed, increment);
        context.Cancellation.ThrowIfCancellationRequested();
        if (function == AtomicsNames.Put)
        {
            Interlocked.Exchange(ref array.Cell(index), value);

            return Term.A(CommonAtomNames.Ok);
        }
        if (function == AtomicsNames.Add || function == AtomicsNames.AddGet)
        {
            long result = Interlocked.Add(ref array.Cell(index), value);

            return function == AtomicsNames.Add ? Term.A(CommonAtomNames.Ok) : AtomicsValues.Term(result, array.Signed);
        }
        if (function == AtomicsNames.Exchange)
            return AtomicsValues.Term(Interlocked.Exchange(ref array.Cell(index), value), array.Signed);
        long desired = AtomicsValues.Value(arguments[3], array.Signed, false);
        context.Cancellation.ThrowIfCancellationRequested();
        long previous = Interlocked.CompareExchange(ref array.Cell(index), desired, value);

        return previous == value ? Term.A(CommonAtomNames.Ok) : AtomicsValues.Term(previous, array.Signed);
    }
}
