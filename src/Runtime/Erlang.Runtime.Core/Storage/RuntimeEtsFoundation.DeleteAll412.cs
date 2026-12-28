namespace Erlang;

internal sealed partial class RuntimeEtsFoundation
{
    internal async ValueTask<Term> CoreDeleteAll412(ProcessContext context, Term identifier, Term holder)
    {
        Task retirement;
        long count;
        EtsDeleteAllWork work;
        lock (gate)
        {
            var table = CoreResolve407(context, identifier, true);
            // Both pinned hash/tree native holder extractors return their argument unchanged.
            // A non-undefined argument is the source's already-completed continuation path.
            if (holder is not Atom { Name: CommonAtomNames.Undefined }) return holder;
            var index = table.Primary420 ?? throw new InvalidOperationException(EtsIndexNames.InvalidIndex);
            count = index.LiveRows.Length;
            work = new EtsDeleteAllWork(context, index, table.FixedCount420 != 0);
            context.Cancellation.ThrowIfCancellationRequested();
            var order = new LinkedList<RuntimeEtsObjectSlot>();
            var change420 = CoreStageIndex420(
                table,
                order,
                CoreRows420(table).Select(slot => slot.Payload),
                context.Cancellation,
                resetDirectory: table.FixedCount420 == 0
            );
            var prepared = CorePrepareRetirement407(context.Self, change420.Retired);
            CorePublishIndex420(table, change420);
            retirement = CoreBeginRetirement407(prepared);
        }
        // Resume on the actor after physical retirement to charge its own turn.
        await retirement;
        await work.Finish(context);

        return Term.I(count);
    }
}
