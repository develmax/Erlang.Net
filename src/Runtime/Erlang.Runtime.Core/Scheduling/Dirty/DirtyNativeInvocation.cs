using System.Runtime.CompilerServices;
namespace Erlang;

internal sealed class DirtyNativeInvocation
{
    private ExecutionContext? execution;
    private Func<ProcessContext, IReadOnlyList<Term>, Term>? body;
    private Term[]? arguments;
    private BeamNativeCallSite? site;
    internal ProcessContext Owner { get; }
    internal DirtyNativeKind Kind { get; }
    internal string Module { get; }
    internal string Function { get; }
    internal TaskCompletionSource<Term> Outcome { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Settled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Running { get; set; }
    private int physicallyExecuting423;
    internal bool PhysicallyExecuting423 => Volatile.Read(ref physicallyExecuting423) != 0;

    internal DirtyNativeInvocation(
        ProcessContext owner,
        DirtyNativeKind kind,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        Func<ProcessContext, IReadOnlyList<Term>, Term> body
    )
    {
        Owner = owner;
        Kind = kind;
        Module = module;
        Function = function;
        this.arguments = arguments.ToArray();
        this.body = body;
        site = owner.ScheduledNativeSite419;
        execution = ExecutionContext.Capture() ?? throw new InvalidOperationException(DirtyNativeNames.NoContext);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal void Execute(DirtyNativeKind kind, bool closing)
    {
        Term? value = null;
        Exception? failure = null;
        try
        {
            if (closing || Owner.Cancellation.IsCancellationRequested) throw new OperationCanceledException(Owner.Cancellation);
            ExecutionContext.Run(
                execution!,
                _ =>
            {
                // Normal actor turns are ThreadStatic, not ExecutionContext state. This
                // dedicated physical worker must never impersonate a normal dispatcher.
                if (RuntimeActorExecutionTurn.IsOwnedBy(Owner) || RuntimeActorExecutionTurn.LaneIdentity != 0
        || DirtyNativeThread.Owner is not null || DirtyNativeThread.Kind != DirtyNativeKind.Normal)
                    throw new InvalidOperationException(DirtyNativeNames.WrongThread);
                ProcessContext? previous = DirtyNativeThread.Owner;
                DirtyNativeKind previousKind = DirtyNativeThread.Kind;
                DirtyNativeThread.Owner = Owner;
                DirtyNativeThread.Kind = kind;
                Volatile.Write(ref physicallyExecuting423, 1);
                try
                {
                    Owner.Runtime.Statistics.RecordSelectedDirtyProcessDispatch(Owner);
                    using var cpu = Owner.Runtime.Statistics.UserCpu.Enter();
                    using var mapComparison = RuntimeNumericMapComparison.EnterThread(Owner.Runtime);
                    using var scheduled = Owner.EnterScheduledNativeSource419(site);
                    try
                    {
                        value = body!(Owner, arguments!);
                    }
                    catch (ErlangException error)
                    {
                        failure = Owner.CaptureNativeFailure(
                            error,
                            Module,
                            Function,
                            arguments!
                        );
                    }
                    catch (Exception error)
                    {
                        failure = error;
                    }
                }
                finally
                {
                    try
                    {
                        DirtyNativeThread.CommitReductions();
                    }
                    finally
                    {
                        Volatile.Write(ref physicallyExecuting423, 0);
                        DirtyNativeThread.Owner = previous;
                        DirtyNativeThread.Kind = previousKind;
                    }
                }
            },
                null
            );
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            // No worker or owner record may retain a previous invocation's source EC,
            // source-argument graph or callback after physical work has completed.
            execution = null;
            body = null;
            arguments = null;
            site = null;
        }
        if (failure is null) Outcome.TrySetResult(value!);
        else if (failure is OperationCanceledException canceled) Outcome.TrySetCanceled(canceled.CancellationToken);
        else
        {
            Outcome.TrySetException(failure);
            _ = Outcome.Task.Exception;
        }
    }

    internal void MarkSettled() => Settled.TrySetResult();

    internal void FailBeforeExecution(Exception failure)
    {
        execution = null;
        body = null;
        arguments = null;
        site = null;
        Outcome.TrySetException(failure);
        _ = Outcome.Task.Exception;
    }
}
