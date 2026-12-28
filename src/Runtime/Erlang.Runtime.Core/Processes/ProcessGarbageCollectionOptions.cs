namespace Erlang;

internal sealed record ProcessGarbageCollectionOptions(bool Async, Term RequestId, Term Type)
{
    // erlang.erl garbage_collect/2 builds a private #gcopt{} before calling
    // get_gc_opts/2. The option tuple is live across the parser's heap tests
    // and dead by the call to erts_internal:garbage_collect/1. The input
    // frame owns the original option pairs throughout the invocation.
    internal static ProcessGarbageCollectionOptions ParseOwned(ProcessContext context, Term options)
    {
        context.Runtime.CheckBeamHeap(context, ProcessGarbageCollectionParameters.OptionWords);
        using var roots = context.TermHeap506.Enter();
        var defaults = (TupleTerm)roots.CreateTupleInto507(
            roots.Reserve(),
            new Term[]
        {
            Term.A(ProcessGarbageCollectionNames.OptionRecord),
            Term.A(ProcessGarbageCollectionNames.Sync),
            Term.A(ProcessGarbageCollectionNames.Major)
        }
        );

        context.Runtime.CheckBeamHeap(context, ProcessGarbageCollectionParameters.OptionLocals);
        using var locals = context.EnterManagedFrame(ProcessGarbageCollectionParameters.OptionLocals);

        return Parse(options, context, defaults);
    }

    public static ProcessGarbageCollectionOptions Parse(Term options)
        => Parse(options, null, null);

    private static ProcessGarbageCollectionOptions Parse(Term options, ProcessContext? context, TupleTerm? defaults)
    {
        bool async = defaults?.Items[1] is TupleTerm;
        Term requestId = Nil.Value;
        Term type = defaults?.Items[2] ?? Term.A(ProcessGarbageCollectionNames.Major);
        while (options is Cons item)
        {
            if (item.Head is not TupleTerm { Items.Count: 2 } option)
                throw new ErlangException(ProcessGarbageCollectionNames.BadOption);
            switch (option.Items[0])
            {
                case Atom { Name: ProcessGarbageCollectionNames.AsyncOption }:
                    async = true;
                    requestId = option.Items[1];
                    break;
                case Atom { Name: ProcessGarbageCollectionNames.TypeOption }:
                    type = option.Items[1];
                    break;
                default:
                    throw new ErlangException(ProcessGarbageCollectionNames.BadOption);
            }
            context?.Runtime.CheckBeamHeap(context, ProcessGarbageCollectionParameters.OptionWords);
            if (context?.InBeamExecution == true) context.BumpBeamReductions(1);
            options = item.Tail;
        }
        if (options is not Nil)
            throw new ErlangException(ProcessGarbageCollectionNames.BadOption);

        return new(async, requestId, type);
    }
}
