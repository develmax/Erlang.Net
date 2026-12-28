namespace Erlang;

internal static class EtsCursorPattern
{
    internal static bool Hole(Term term) => term is Atom { Name: MatchSpecNames.Wildcard } || MatchSpecCompiler.Variable(term, out _);

    internal static bool ContainsMap(Term term)
    {
        var pending = new Stack<Term>();
        pending.Push(term);
        while (pending.TryPop(out var current))
        {
            if (current is MapTerm) return true;
            if (current is TupleTerm tuple) foreach (var item in tuple.Items) pending.Push(item);
            else if (current is Cons cell)
            {
                pending.Push(cell.Head);
                pending.Push(cell.Tail);
            }
        }

        return false;
    }

    internal static bool FullyBound(Term term)
    {
        var pending = new Stack<Term>();
        pending.Push(term);
        while (pending.TryPop(out var current))
        {
            if (Hole(current) || current is MapTerm) return false;
            if (current is TupleTerm tuple) foreach (var item in tuple.Items) pending.Push(item);
            else if (current is Cons cell)
            {
                pending.Push(cell.Head);
                pending.Push(cell.Tail);
            }
        }

        return true;
    }

    internal static EtsCursorBounds Analyze(Term specification, long position)
    {
        EtsCursorBoundness overall = EtsCursorBoundness.Impossible;
        Term? least = null, most = null;
        var keys = new List<Term>();
        bool hashBound = true;
        foreach (var term in Cons.Items(specification))
        {
            var head = ((TupleTerm)term).Items[0];
            Term? key = head is TupleTerm tuple && position <= tuple.Items.Count ? tuple.Items[(int)position - 1] : null;
            EtsCursorBoundness kind = Hole(head) ? EtsCursorBoundness.Unbound : key is null ? EtsCursorBoundness.Impossible : FullyBound(key) ? EtsCursorBoundness.Bound : !Hole(key) && !ContainsMap(key) ? EtsCursorBoundness.Partial : EtsCursorBoundness.Unbound;
            if ((int)kind < (int)overall) overall = kind;
            if (kind is EtsCursorBoundness.Partial or EtsCursorBoundness.Bound)
            {
                if (least is null || Extreme(key!, least, false)) least = key;
                if (most is null || Extreme(key!, most, true)) most = key;
            }
            if (Hole(head) || key is not null && !FullyBound(key)) hashBound = false;
            else if (key is not null && !keys.Any(old => old.Equals(key))) keys.Add(key);
        }
        if (overall == EtsCursorBoundness.Bound && TermOrder.Compare(least!, most!) != 0) overall = EtsCursorBoundness.Partial;

        return new(
            overall,
            least,
            most,
            hashBound ? keys : null
        );
    }

    internal static int PartlyCompare(Term pattern, Term actual)
    {
        var pending = new Stack<(Term Pattern, Term Actual)>();
        pending.Push((pattern, actual));
        while (pending.TryPop(out var pair))
        {
            if (Hole(pair.Pattern)) return 0;
            if (ReferenceEquals(pair.Pattern, pair.Actual)) continue;
            if (pair.Pattern is TupleTerm left && pair.Actual is TupleTerm right)
            {
                int size = left.Items.Count.CompareTo(right.Items.Count);
                if (size != 0) return size;
                for (int i = left.Items.Count - 1; i >= 0; i--) pending.Push((left.Items[i], right.Items[i]));
            }
            else if (pair.Pattern is Cons a && pair.Actual is Cons b)
            {
                pending.Push((a.Tail, b.Tail));
                pending.Push((a.Head, b.Head));
            }
            else
            {
                int compared = TermOrder.Compare(pair.Pattern, pair.Actual);
                if (compared != 0) return compared;
            }
        }

        return 0;
    }

    // do_partly_bound_can_match_lesser/greater descend tuples and lists.
    // Keep the pending siblings off the host stack, including long list tails.
    private static bool Extreme(Term a, Term b, bool greater)
    {
        var pending = new Stack<(Term Left, Term Right)>();
        pending.Push((a, b));
        while (pending.TryPop(out var pair))
        {
            var (left, right) = pair;
            if (Hole(left)) return !Hole(right);
            if (Hole(right)) return false;
            if (ReferenceEquals(left, right)) continue;
            if (left is TupleTerm first && right is TupleTerm second)
            {
                int size = first.Items.Count.CompareTo(second.Items.Count);
                if (size != 0)
                {
                    // A false arity test returns without setting *done in OTP.
                    if (greater ? size > 0 : size < 0) return true;
                    continue;
                }
                for (int i = first.Items.Count - 1; i >= 0; i--)
                    pending.Push((first.Items[i], second.Items[i]));
            }
            else if (left is Cons x && right is Cons y)
            {
                pending.Push((x.Tail, y.Tail));
                pending.Push((x.Head, y.Head));
            }
            else
            {
                int order = TermOrder.Compare(left, right);
                if (order != 0 || left.GetType() != right.GetType())
                    return greater ? order > 0 : order < 0;
            }
        }

        return false;
    }
}
