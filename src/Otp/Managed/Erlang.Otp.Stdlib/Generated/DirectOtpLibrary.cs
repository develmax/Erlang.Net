namespace Erlang;

// Call and comprehension forms admitted by the direct library compiler.
internal static class DirectOtpLibrary
{
    internal static async ValueTask<Term> InvokeTail(
        ProcessContext context,
        CollectionFrame frame,
        Term function,
        IReadOnlyList<Term> arguments
    )
    {
        // A tail call_fun has a faulting instruction but no return location.
        if (function is FunctionTerm callback && callback.Arity == arguments.Count)
            return await context.InvokeLibraryCallback(callback, arguments);
        Term reason = function is FunctionTerm
            ? Term.Tuple(Term.A(ErlangErrorReasons.BadArity), Term.Tuple(function, Cons.From(arguments)))
            : Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), function);

        throw frame.Error(context, reason);
    }

    internal static MapTerm Put(
        ProcessContext context,
        CollectionFrame frame,
        Term source,
        Term key,
        Term value,
        bool exact = false
    )
    {
        if (source is not MapTerm map)
            throw frame.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMap), source));

        if (exact && !map.TryGet(key, out _))
            throw frame.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadKey), key));

        return map.SourcePut(key, value);
    }

    internal static async ValueTask<Term> Filter(
        ProcessContext context,
        CollectionFrame frame,
        Term source,
        Term excluded
    )
    {
        if (source is not MapTerm map)
            throw frame.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), source));
        var result = new List<KeyValuePair<Term, Term>>();
        foreach (var entry in map.Entries)
        {
            await context.ChargeAsync(1);
            if (!entry.Value.Equals(excluded))
                result.Add(entry);
        }

        return new MapTerm(result);
    }

    internal static async ValueTask<Term> Select(
        ProcessContext context,
        string module,
        string name,
        int line,
        Term rows,
        ErlangFunction predicate
    )
    {
        var values = new List<Term>();
        var test = new CollectionFrame(
            module,
            name,
            1,
            line
        );
        var tail = new CollectionFrame(
            module,
            name,
            1,
            line
        );
        IDisposable? pending = null;
        try
        {
            while (rows is Cons cell)
            {
                Term result;
                using (test.Enter(context))
                    result = await predicate(context, [cell.Head]);
                if (result is Atom { Name: ErlangBooleanAtoms.True })
                {
                    values.Add(cell.Head);
                    pending ??= tail.Enter(context);
                }
                else if (result is not Atom { Name: ErlangBooleanAtoms.False })
                    throw test.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadFilter), result));
                rows = cell.Tail;
            }
            if (rows is not Nil)
                throw test.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), rows));

            return Cons.From(values);
        }
        finally
        {
            pending?.Dispose();
        }
    }
}
