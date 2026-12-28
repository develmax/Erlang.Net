namespace Erlang;

internal static class ErlangTupleBifs
{
    public static Term FromList(Term value)
    {
        int count = 0;
        Term tail = value;
        while (tail is Cons cell)
        {
            if (count == ErlangTupleLimits.MaximumArity)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            count++;
            tail = cell.Tail;
        }
        if (tail is not Nil)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        return new TupleTerm(Cons.Items(value));
    }

    public static int Index(Term value, int maximum)
    {
        if (value is not Integer integer || integer.Value < 1 || integer.Value > maximum)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        return (int)integer.Value - 1;
    }

    public static Term Change(string operation, IReadOnlyList<Term> arguments)
    {
        int tupleArgument = operation == ErlangBasicBifNames.AppendElement ? 0 : 1;
        if (arguments[tupleArgument] is not TupleTerm tuple)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (operation == ErlangBasicBifNames.AppendElement && tuple.Items.Count >= ErlangTupleLimits.MaximumArity)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        var items = tuple.Items.ToList();
        if (operation == ErlangBasicBifNames.AppendElement)
            items.Add(arguments[1]);
        else
        {
            int index = Index(arguments[0], items.Count + (operation == ErlangBasicBifNames.InsertElement ? 1 : 0));
            if (operation == ErlangBasicBifNames.DeleteElement)
                items.RemoveAt(index);
            else if (operation == ErlangBasicBifNames.InsertElement)
                items.Insert(index, arguments[2]);
            else
                items[index] = arguments[2];
        }

        return new TupleTerm(items);
    }

    public static Term Create(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        if (arguments[0] is not Integer size || size.Value < 0 || size.Value > ErlangTupleLimits.MaximumArity)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        var items = Enumerable.Repeat(arguments[1], (int)size.Value).ToArray();
        if (arguments.Count == 3)
        {
            try
            {
                foreach (Term item in Cons.Items(arguments[2]))
                {
                    if (item is not TupleTerm { Items.Count: 2 } pair)
                        throw new ErlangException(ErlangErrorReasons.BadArgument);
                    items[Index(pair.Items[0], items.Length)] = pair.Items[1];
                }
            }
            catch (ErlangException)
            {
                // make_tuple_3 has already consumed the cells when the
                // initialiser list fails. Unwinding drops the temporary root.
                Allocate(context, items);
                throw;
            }
        }

        return Allocate(context, items) ?? new TupleTerm(items);
    }

    private static Term? Allocate(ProcessContext context, Term[] items)
    {
        // bif.c make_tuple_2 and make_tuple_3 use one HAlloc for the
        // header and elements. A result that spills must stay in a fragment
        // until the JIT pressure check or a later sweep moves its live cells.
        if (items.Length != 0 && context.CurrentOwned506 is
            { BindingKind507: OwnedBindingKind.LocalValueBif354, CanBorrow507: true, IsDisposed: false } call
            && call.OwnsContext507(context) && RuntimeActorExecutionTurn.IsOwnedBy(context))
        {
            var fragment = context.TermHeap506.ReserveBifWords(items.Length + 1L, context.StackWords(0));

            return call.Frame.CreateSnapshotTuple(call.ResultSlot507, items, fragment);
        }

        return null;
    }
}
