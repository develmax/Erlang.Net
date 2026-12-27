namespace Erlang;

public sealed partial class ProcessRuntime
{
    // beam_common.c erts_hibernate and emu/trace_instrs.tab i_hibernate.
    // The existing instruction pointer, handlers and stack must survive.
    // There is no transfer to erlang:apply/3 and no incoming X argument.
    internal async ValueTask<Term> HibernateInPlace(ProcessContext context)
    {
        if (context.Mailbox.Count != 0)
        {
            // Schedule out even with an admitted message. The message
            // remains in the queue and there is no compacting collection.
            await Task.Yield();
            await context.Mailbox.WaitForMessage(context.Cancellation);

            return Term.A(ProcessHibernateNames.Completed);
        }
        var heap = context.TermHeap506;
        heap.EnsureInitialCapacity();
        CollectAtProcessSafePoint(
            context,
            true,
            hibernate: true,
            keepFrames: true
        );
        bool hasStack = context.StackWords(context.OwnedWords504.Snapshot.ReservedWords) != 0;
        var sleep = heap.BeginHibernateWithFrames(context.MaximumHeap.Size != 0, hasStack);
        try
        {
            context.WaitingForHibernateInstruction = true;
            // WaitForMessage rechecks signal admission before blocking,
            // closing the race with a send during the physical sweep.
            await context.Mailbox.WaitForMessage(context.Cancellation);
        }
        finally
        {
            context.WaitingForHibernateInstruction = false;
            heap.EndHibernate(sleep);
        }

        return Term.A(ProcessHibernateNames.Completed);
    }
}
