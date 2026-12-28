namespace Erlang;

public sealed partial class ProcessRuntime
{
    // Check only from the running actor, outside signal and mailbox locks.
    // Never force a moving collection at a reduction checkpoint.
    internal void CheckMaximumHeap(
        ProcessContext context,
        bool afterCollection = false,
        ulong collectionBudget = 0,
        Term? beforeSweep = null
    )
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
        // At a reduction checkpoint no copying space was requested. Spare
        // cells in a nonmoving slab must not trigger a second kill after the
        // allocation instruction already passed its GC budget check.
        if (!afterCollection && total > limit.Size)
            total -= Math.Min(total, context.UnoccupiedSlabWords);
        // erl_gc.c has_reached_max_heap_size adds binary overhead to its
        // local comparison only. reached_max_heap_size logs the original
        // heap total, even when overhead alone made the request fail.
        ulong reported = total;
        if (limit.Shared == true)
        {
            if (afterCollection) total += context.SharedBinaryWords;
            else if (total <= limit.Size) return;
        }
        if (total <= limit.Size)
        {
            // A small intermediate allocation between a collection and its
            // pending instruction does not start another warning interval.
            if (afterCollection) context.HeapWarningSent = false;

            return;
        }
        try
        {
            // Debounce repeated reduction checks, but each GC attempt has
            // its own peak and can independently emit a VM notice.
            if (limit.Log == true && (afterCollection || !context.HeapWarningSent))
            {
                context.HeapWarningSent = true;
                var info = beforeSweep ?? context.CollectionDetails().Details;
                // The asynchronous system logger may read the notice after
                // the process and its BEAM line-table frame have retired.
                var trace = OwnedTermDetachedCopy.Copy(this, context.SnapshotCurrentStackTrace());
                var args = Term.List(
                    context.Self,
                    new Integer(limit.Size),
                    new Integer(reported),
                    CoreModules.Boolean(limit.Kill == true),
                    CoreModules.Boolean(true),
                    Term.I(context.Mailbox.Count),
                    info,
                    trace
                );
                DeliverVmNotice(
                    context,
                    Term.Tuple(
                        Term.A(DebugInternalNames.Log),
                        Term.A(DebugInternalNames.Error),
                        Term.String(ProcessHeapLimit.WarningFormat),
                        args,
                        EmulatorMetadata(context, DebugInternalNames.Error)
                    )
                );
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
