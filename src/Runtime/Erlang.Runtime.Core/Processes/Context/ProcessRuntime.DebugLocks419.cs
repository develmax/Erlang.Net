namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal bool HasDisabledLockCounting419 => !DebugLockNames.BuildHasLockCounting;

    internal void RequireDebugLocksActor419(ProcessContext context)
    {
        lock (gate)
        {
            if (!ReferenceEquals(context.Runtime, this)) throw new ArgumentException(DebugLockNames.Foreign, nameof(context));
            RequireEtsFoundationActor(context);
            context.Cancellation.ThrowIfCancellationRequested();
            if (!HasDisabledLockCounting419) throw new InvalidOperationException(DebugLockNames.WrongProfile);
        }
    }
}
