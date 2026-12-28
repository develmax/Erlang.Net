namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal async ValueTask<Term> ExecuteDebugDirty424(
        ProcessContext context,
        string function,
        IReadOnlyList<Term> arguments
    )
    {
        lock (gate)
        {
            if (!ReferenceEquals(context.Runtime, this)) throw new ArgumentException(DebugDirtyNames.Foreign);
            RequireEtsFoundationActor(context);
            context.Cancellation.ThrowIfCancellationRequested();
        }
        int arity = function == DebugDirtyNames.Dispatch ? 3 : 2;
        if (arguments.Count != arity) throw new ArgumentException(DebugDirtyNames.Arguments);
        DirtyNativeKind kind;
        int first = 0;
        if (function == DebugDirtyNames.Dispatch)
        {
            first = 1;
            kind = arguments[0] is Atom mode ? mode.Name switch
            {
                DebugDirtyNames.Normal => DirtyNativeKind.Normal,
                DebugDirtyNames.Cpu => DirtyNativeKind.Cpu,
                DebugDirtyNames.Io => DirtyNativeKind.Io,
                _ => throw context.CaptureNativeFailure(
                    new ErlangException(ErlangErrorReasons.BadArgument),
                    DebugDirtyNames.Module,
                    function,
                    arguments
                )
            } : throw context.CaptureNativeFailure(
                new ErlangException(ErlangErrorReasons.BadArgument),
                DebugDirtyNames.Module,
                function,
                arguments
            );
        }
        else kind = function == DebugDirtyNames.Cpu ? DirtyNativeKind.Cpu : DirtyNativeKind.Io;
        var step = new DebugDirtyStep(kind, arguments[first], arguments[first + 1]);
        // OTP retains the original BIF and original argv across every nested
        // schedule_bif transition (dirty_bif_SUITE multischedule_exception).
        IReadOnlyList<Term> sourceArguments = arguments;
        string sourceFunction = function;
        BeamNativeCallSite? sourceSite = context.ScheduledNativeSite419;
        bool rescheduled = false;
        while (true)
        {
            DebugDirtyStep active = step;
            Term result;
            if (active.Kind == DirtyNativeKind.Normal)
            {
                var scheduler = context.ActorTaskScheduler ?? throw new InvalidOperationException(DebugDirtyNames.NormalScheduler);
                // beam_debug.c executes an initial normal request directly.
                // A reschedule or a call made off-turn still needs the actual
                // normal actor scheduler, including after dirty IO.
                string currentFunction = sourceFunction;
                IReadOnlyList<Term> currentArguments = sourceArguments;
                bool scheduledContinuation = rescheduled;

                ValueTask<Term> InvokeNormal()
                {
                    lock (gate)
                    {
                        RequireEtsFoundationActor(context);
                        context.Cancellation.ThrowIfCancellationRequested();
                    }
                    if (!RuntimeActorExecutionTurn.IsOwnedBy(context)) throw new InvalidOperationException(DebugDirtyNames.NormalScheduler);
                    using var scheduled = scheduledContinuation ? context.EnterScheduledNativeSource419(sourceSite) : null;
                    try
                    {
                        return ValueTask.FromResult(DebugDirtyOperations.Execute(this, context, active));
                    }
                    catch (ErlangException error)
                    {
                        throw context.CaptureNativeFailure(
                            error,
                            DebugDirtyNames.Module,
                            currentFunction,
                            currentArguments
                        );
                    }
                }

                result = !scheduledContinuation && RuntimeActorExecutionTurn.IsOwnedBy(context)
                    ? await InvokeNormal()
                    : await scheduler.Invoke(InvokeNormal);
            }
            else
            {
                result = await ScheduleDirtyNative419(
                    context,
                    active.Kind,
                    DebugDirtyNames.Module,
                    sourceFunction,
                    sourceArguments,
                    (owner, _) => DebugDirtyOperations.Execute(this, owner, active)
                );
            }
            if (active.Next is null) return result;
            step = active.Next;
            rescheduled = true;
        }
    }

    internal bool DebugDirtyExiting424(ProcessContext context)
    {
        lock (gate) return context.Terminated || context.Cancellation.IsCancellationRequested;
    }

    internal void DebugDirtySend424(ProcessContext source, Term target, string tag)
    {
        lock (gate)
        {
            if (target is Pid pid && ReferenceEquals(pid.LocalIdentity, LocalIdentity)
                && processes.TryGetValue(pid, out var receiver) && !receiver.Terminated)
                receiver.Mailbox.SendTraced(
                    Term.Tuple(Term.A(tag), source.Self),
                    null,
                    preserve: false,
                    from: source.Self
                );
        }
    }
}
