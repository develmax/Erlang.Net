namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal Term ChangeDirtyCpuOnline(ProcessContext context, Term value)
    {
        int count = ProcessSchedulerValues.Parse(value, dirtyCpuSchedulerCount);
        DirtyNativeOwner owner;
        lock (gate)
        {
            RequireEtsFoundationActor(context);
            context.Cancellation.ThrowIfCancellationRequested();
            owner = GetDirtyNativeOwner419();
        }

        return Term.I(actorDispatcher.ChangeDirtyCpuOnline(owner, count));
    }

    // The dispatcher holds the scheduler lock, so this must not take the runtime gate.
    internal void ScaleDirtyCpuOnline(int previous, int requested)
        => dirtyNative419!.ScaleCpuOnline(ActorDispatchCapacity, previous, requested);

    internal bool TryDirtySchedulerInfo419(ProcessContext context, Term query, out Term result)
    {
        result = Nil.Value;
        if (query is not Atom atom) return false;
        if (atom.Name == ProcessSchedulerNames.Identity
            && DirtyNativeThread.Read(context) != DirtyNativeKind.Normal)
        {
            result = Term.I(DirtyNativeSchedulerNames.DirtySchedulerIdentity);

            return true;
        }
        if (atom.Name is not (DirtyNativeSchedulerNames.Cpu
            or DirtyNativeSchedulerNames.CpuOnline or DirtyNativeSchedulerNames.Io)) return false;
        DirtyNativeOwner owner;
        lock (gate)
        {
            RequireEtsFoundationActor(context);
            context.Cancellation.ThrowIfCancellationRequested();
            owner = GetDirtyNativeOwner419();
        }
        // Queries admit the configured physical lanes too. Counts therefore
        // never borrow normal dispatcher capacity or claim nonexistent lanes.
        owner.EnsureStarted();
        result = Term.I(atom.Name switch
        {
            DirtyNativeSchedulerNames.Io => owner.IoWorkerCount522,
            DirtyNativeSchedulerNames.CpuOnline => owner.CpuWorkersOnline,
            _ => owner.CpuWorkerCount
        });

        return true;
    }
}
