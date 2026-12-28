namespace Erlang.Otp;

internal static class ProcLibStartup
{
    public static void Register(ModuleRegistry registry)
    {
        foreach (bool link in new[] { false, true })
        {
            string function = link ? ProcLibStartupNames.StartLink : ProcLibStartupNames.Start;
            foreach (int arity in new[] { 3, 4 })
                registry.Register(
                    ProcLibNames.Module,
                    function,
                    arity,
                    (context, arguments) => Start(context, arguments, link)
                );
        }
        foreach (int arity in new[] { 2, 3 })
            registry.Register(
                ProcLibNames.Module,
                ProcLibStartupNames.InitFail,
                arity,
                Fail
            );
    }

    private static async ValueTask<Term> Start(ProcessContext context, IReadOnlyList<Term> arguments, bool link)
    {
        var initialization = await ProcLib.PrepareSpawn(
            context,
            arguments.Take(3).ToArray(),
            link,
            arguments
        );
        Term options = link ? Term.List(ProcLibStartupAtoms.Link, ProcLibStartupAtoms.Monitor) : Term.List(ProcLibStartupAtoms.Monitor);
        var spawned = context.Runtime.SpawnMonitorTraced(
            context,
            initialization.Body,
            link,
            initialization.Description with { Options = options }
        );

        return await WaitInitialization(
            context,
            spawned.Process.Pid,
            spawned.Reference,
            arguments.Count == 4 ? arguments[3] : ProcLibStartupAtoms.Infinity
        );
    }

    internal static async ValueTask<Term> WaitInitialization(
        ProcessContext context,
        Pid child,
        ReferenceTerm reference,
        Term timeoutValue
    )
        => await WaitInitializationCore(
            context,
            child,
            reference,
            timeoutValue,
            false
        );

    internal static async ValueTask<Term> WaitMonitoredInitialization(
        ProcessContext context,
        Pid child,
        ReferenceTerm reference,
        Term timeoutValue
    ) => await WaitInitializationCore(
        context,
        child,
        reference,
        timeoutValue,
        true
    );

    private static async ValueTask<Term> WaitInitializationCore(
        ProcessContext context,
        Pid child,
        ReferenceTerm reference,
        Term timeoutValue,
        bool keepMonitor
    )
    {
        using var frame = ProcLibSourceSites.TailCall(context,
            keepMonitor ? ProcLibStartupNames.SyncStartMonitor : ProcLibStartupNames.SyncStart, 2);
        TupleTerm? response;
        using (context.EnterSourceCallSite(ProcLibNames.Module,
            keepMonitor ? ProcLibSourceSites.SyncMonitor : ProcLibSourceSites.Sync))
        {
            try
            {
                // The mailbox must still look for an already queued reply
                // before evaluating a possibly invalid timeout value.
                response = await context.ReceiveErlangAsync(
                    value =>
                    value is TupleTerm { Items: [var tag, var sender, _] } tuple &&
                        (tag.Equals(ProcLibAtoms.Ack) || tag.Equals(ProcLibStartupAtoms.Nack)) && sender.Equals(child) ? tuple :
                    IsDown(value, child, reference) ? (TupleTerm)value : null,
                    timeoutValue
                );
            }
            catch (ErlangException error) when (frame is not null && error.Reason.Equals(Term.A(ErlangErrorReasons.TimeoutValue)))
            {
                throw context.CaptureSourceFailure(error);
            }
        }
        if (response is null)
        {
            context.Runtime.Unlink(context, child);
            context.Runtime.Exit(context, child, ProcLibStartupAtoms.Kill);
            await FlushLinkedExit(context, child);
            TupleTerm down = await AwaitDown(context, child, reference);

            return await Complete(
                context,
                Term.Tuple(ProcLibStartupAtoms.Error, ProcLibStartupAtoms.Timeout),
                reference,
                keepMonitor,
                down
            );
        }
        if (response.Items[0].Equals(ProcLibAtoms.Ack))
        {
            if (!keepMonitor)
                context.Runtime.Demonitor(context, reference, flush: true);

            return await Complete(
                context,
                response.Items[2],
                reference,
                keepMonitor
            );
        }
        context.Runtime.Unlink(context, child);
        await FlushLinkedExit(context, child);
        if (response.Items.Count == StartupHandshakeLayout.DownFields)
            return await Complete(
                context,
                Term.Tuple(ProcLibStartupAtoms.Error, response.Items[StartupHandshakeLayout.DownReasonIndex]),
                reference,
                keepMonitor,
                response
            );
        TupleTerm rejected = await AwaitDown(context, child, reference);

        return await Complete(
            context,
            response.Items[2],
            reference,
            keepMonitor,
            rejected
        );
    }

    private static async ValueTask<Term> Complete(
        ProcessContext context,
        Term result,
        ReferenceTerm reference,
        bool keepMonitor,
        TupleTerm? down = null
    )
    {
        if (!keepMonitor)
            return result;
        if (down is not null)
            await context.Runtime.Modules.Call(
                context,
                ProcLibNames.Erlang,
                ProcLibNames.Send,
                context.Self,
                down
            );

        return Term.Tuple(result, reference);
    }

    private static bool IsDown(Term value, Pid child, ReferenceTerm reference) => value is TupleTerm
    {
        Items: [var tag, var monitor, var kind, var target, _]
    } && tag.Equals(ProcLibStartupAtoms.Down) && monitor.Equals(reference) && kind.Equals(ProcLibStartupAtoms.Process) && target.Equals(child);

    private static async ValueTask FlushLinkedExit(ProcessContext context, Pid child)
    {
        await context.ReceiveAsync(
            value => value is TupleTerm { Items: [var tag, var sender, _] } tuple && tag.Equals(ProcLibStartupAtoms.LinkedExit) && sender.Equals(child) ? tuple : null,
            TimeSpan.Zero
        );
    }

    private static async ValueTask<TupleTerm> AwaitDown(ProcessContext context, Pid child, ReferenceTerm reference)
    {
        var down = await context.ReceiveAsync(value => IsDown(value, child, reference) ? (TupleTerm)value : null);

        return down!;
    }

    private static async ValueTask<Term> Fail(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        Term parent = arguments.Count == 3 ? arguments[0] : ProcLib.Parent(context, ProcLibSourceSites.NackParent);
        Term result = arguments[arguments.Count - 2];
        Term exception = arguments[arguments.Count - 1];
        using var frame = ProcLibSourceSites.TailCall(context, ProcLibStartupNames.InitFail, 3);
        using (context.EnterSourceCallSite(ProcLibNames.Module, ProcLibSourceSites.SendNack))
        {
            await context.Runtime.Modules.Call(
                context,
                ProcLibNames.Erlang,
                ProcLibNames.Send,
                parent,
                Term.Tuple(ProcLibStartupAtoms.Nack, context.Self, result)
            );
        }
        switch (exception)
        {
            case TupleTerm { Items: [Atom { Name: ProcLibStartupNames.Error }, var reason] }:
                return await Reject(ProcLibStartupNames.Error, reason, ProcLibSourceSites.FailedError);

            case TupleTerm { Items: [Atom { Name: ProcLibStartupNames.Exit }, var reason] }:
                return await Reject(ProcLibStartupNames.Exit, reason, ProcLibSourceSites.FailedExit);

            case TupleTerm { Items: [Atom { Name: ProcLibStartupNames.Throw }, var reason] }:
                return await Reject(ProcLibStartupNames.Throw, reason, ProcLibSourceSites.FailedThrow);

            case TupleTerm { Items: [var kind, var reason, var stack] }:
                {
                    using var raisedSite = context.EnterSourceCallSite(ProcLibNames.Module, ProcLibSourceSites.FailedRaise);
                    Term raised = await context.Runtime.Modules.Call(
                        context,
                        ProcLibNames.Erlang,
                        ProcLibStartupNames.Raise,
                        kind,
                        reason,
                        stack
                    );

                    return await context.Runtime.Modules.Call(
                        context,
                        ProcLibNames.Erlang,
                        ProcLibStartupNames.Error,
                        raised,
                        Term.List(parent, result, exception)
                    );
                }

            default:
                {
                    var failure = new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), exception));
                    using var site = context.EnterSourceCallSite(ProcLibNames.Module, ProcLibSourceSites.Failed);
                    throw site is null ? failure : context.CaptureSourceFailure(failure);
                }
        }

        async ValueTask<Term> Reject(string function, Term why, Term location)
        {
            using var site = context.EnterSourceCallSite(ProcLibNames.Module, location);

            return await context.Runtime.Modules.Call(
                context,
                ProcLibNames.Erlang,
                function,
                why
            );
        }
    }
}
