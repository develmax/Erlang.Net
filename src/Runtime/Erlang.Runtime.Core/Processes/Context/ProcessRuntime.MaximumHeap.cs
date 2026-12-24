namespace Erlang;

public sealed partial class ProcessRuntime
{
    // Check only from the running actor, outside signal and mailbox locks.
    // Never force a moving collection at a reduction checkpoint.
    internal void CheckMaximumHeap(ProcessContext context, bool afterCollection = false, ulong collectionBudget = 0)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(context) || context.Mailbox.DeferredGateHeld
            || System.Threading.Monitor.IsEntered(gate) || context.Terminated)
            return;
        var limit = context.MaximumHeap;
        var memory = context.PhysicalMemory();
        // Mailbox import and dictionary insertion may temporarily hold two
        // BinRefs for one message. Only a committed sweep distinguishes a
        // discarded transport copy from two independently retained headers.
        ulong total = Math.Max((ulong)memory.Total, collectionBudget);
        if (limit.Shared == true)
        {
            if (afterCollection) total += context.SharedBinaryWords;
            else if (total <= limit.Size) return;
        }
        if (total <= limit.Size)
        {
            context.HeapWarningSent = false;

            return;
        }
        try
        {
            // Debounce repeated reduction checks, but each GC attempt has
            // its own peak and can independently emit a VM notice.
            if (limit.Log == true && (afterCollection || !context.HeapWarningSent))
            {
                context.HeapWarningSent = true;
                var info = context.CollectionDetails().Details;
                var args = Term.List(context.Self, new Integer(limit.Size), new Integer(total),
                    CoreModules.Boolean(limit.Kill == true), CoreModules.Boolean(true),
                    Term.I(context.Mailbox.Count), info, context.SnapshotCurrentStackTrace());
                DeliverVmNotice(context, Term.Tuple(
                    Term.A(DebugInternalNames.Log), Term.A(DebugInternalNames.Error),
                    Term.String(ProcessHeapLimit.WarningFormat), args, EmulatorMetadata(context, DebugInternalNames.Error)));
            }
        }
        finally
        {
            if (limit.Kill == true)
            {
                TerminateWithSequencePreparation(context, Term.A(ProcessExitReasons.Killed));
                context.Cancellation.ThrowIfCancellationRequested();
            }
        }
    }
}
