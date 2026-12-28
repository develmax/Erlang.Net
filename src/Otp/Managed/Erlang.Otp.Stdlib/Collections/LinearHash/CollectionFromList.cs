namespace Erlang;

// The two linear-hash constructors use lists:foldl/3. A non-list start and
// an improper tail are separate OTP failure paths, after the reached prefix.
internal static class CollectionFromList
{
    private static readonly CollectionFrame initial = new(
        ListModuleNames.Module,
        ListModuleNames.FoldLeft,
        3,
        2464
    );
    private static readonly CollectionFrame first = new(
        ListModuleNames.Module,
        ListModuleNames.FoldLeft,
        3,
        2465
    );
    private static readonly CollectionFrame tail = new(
        ListModuleNames.Module,
        "foldl_1",
        3,
        2469
    );
    private static readonly CollectionFrame next = new(
        ListModuleNames.Module,
        "foldl_1",
        3,
        2470
    );

    internal static async ValueTask<Term> Fold(
        ProcessContext context,
        Term list,
        Term empty,
        Func<ProcessContext, Term, Term, Term> insert
    )
    {
        if (list is not (Cons or Nil))
            throw initial.Case(context, list);

        Term result = empty;
        var frame = first;
        while (list is Cons cell)
        {
            await context.ReduceAsync();
            using (frame.Enter(context))
                result = insert(context, cell.Head, result);
            frame = next;
            list = cell.Tail;
        }

        if (list is not Nil)
        {
            var callback = new FunctionTerm(2, (execution, args) => ValueTask.FromResult(insert((ProcessContext)execution, args[0], args[1])));

            throw tail.Clause(context, [callback, result, list]);
        }

        return result;
    }
}
