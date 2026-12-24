namespace Erlang;

public sealed partial class ProcessRuntime
{
    // Check only from the running actor, outside signal and mailbox locks.
    // Never force a moving collection at a reduction checkpoint.
    internal void CheckMaximumHeap(ProcessContext context)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(context) || context.Mailbox.DeferredGateHeld
            || System.Threading.Monitor.IsEntered(gate) || context.Terminated)
            return;
        var limit = context.MaximumHeap;
        var memory = context.PhysicalMemory();
        ulong total = (ulong)memory.Total + (limit.Shared == true ? context.SharedBinaryWords : 0);
        if (total <= limit.Size)
        {
            context.HeapWarningSent = false;

            return;
        }
        try
        {
            if (limit.Log == true && !context.HeapWarningSent)
            {
                context.HeapWarningSent = true;
                var info = Term.List(
                    Term.Tuple(Term.A(ProcessInfoResourceNames.HeapSize), new Integer(memory.Heap)),
                    Term.Tuple(Term.A(ProcessInfoResourceNames.StackSize), new Integer(memory.Stack)),
                    Term.Tuple(Term.A(ProcessInfoResourceNames.TotalHeapSize), new Integer(memory.Total))
                );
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
