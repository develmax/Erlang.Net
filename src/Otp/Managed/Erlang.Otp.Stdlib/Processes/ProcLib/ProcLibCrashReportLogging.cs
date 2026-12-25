namespace Erlang.Otp;

internal static class ProcLibCrashReportLogging
{
    public static async ValueTask<Term> Report(
        ProcessContext context,
        string exceptionClass,
        Term reason,
        Term initialCall,
        Term stackTrace
    )
    {
        await context.ReduceAsync(); // crash_report
        if (IsSuppressed(exceptionClass, reason))
            return ProcLibAtoms.Ok;
        // logger:allow, logger_config:allow, level lookup and comparison.
        await context.ChargeAsync(4);
        Term allowed = await context.Runtime.Modules.Call(
            context,
            ProcLibCrashReportNames.Logger,
            ProcLibCrashReportNames.Allow,
            ProcLibCrashReportAtoms.Error,
            ProcLibAtoms.Module
        );
        if (allowed.Equals(ProcLibCrashReportAtoms.False))
            return ProcLibAtoms.Ok;
        if (!allowed.Equals(ProcLibCrashReportAtoms.True))
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), allowed));
        var builder = new ProcLibCrashReportBuilder(
            context,
            () => context.Runtime.Modules.Call(context, ProcLibCrashReportNames.ErrorLogger, ProcLibCrashReportNames.GetFormatDepth),
            term => context.Runtime.Modules.Call(
                context,
                ProcLibCrashReportNames.ErrorLogger,
                ProcLibCrashReportNames.LimitTerm,
                term
            )
        );
        // Keep the exception and initial call live during asynchronous lookups.
        // The complete report takes ownership of both before dispatch.
        var heap = context.TermHeap506;
        using var saved = heap.Enter();
        saved.Retain(Term.Tuple(Term.A(exceptionClass), reason, stackTrace));
        saved.Retain(initialCall);
        long before = heap.CapacityWords;
        // crash_report trims three of its four Y registers after allow.
        Term report;
        using (context.EnterManagedFrame(1))
        {
            report = await builder.Build(
                exceptionClass,
                reason,
                initialCall,
                stackTrace
            );
        }
        Term message = Map(
            (ProcLibCrashReportNames.Label, Term.Tuple(ProcLibAtoms.Module, Term.A(ProcLibCrashReportNames.Crash))),
            (ProcLibCrashReportNames.Report, report)
        );
        Term metadata = Map(
            (ProcLibCrashReportNames.Domain, Term.List(Term.A(ProcLibCrashReportNames.OtpDomain), Term.A(ProcLibCrashReportNames.SaslDomain))),
            (ProcLibCrashReportNames.ReportCallback, ProcLibCrashReportAtoms.ReportCallback),
            (ProcLibCrashReportNames.LoggerFormatter, Map((ProcLibCrashReportNames.Title, Term.String(ProcLibCrashReportNames.CrashTitle)))),
            (ProcLibCrashReportNames.ErrorLogger, Map(
                (ProcLibCrashReportNames.Tag, Term.A(ProcLibCrashReportNames.ErrorReport)),
                (ProcLibCrashReportNames.Type, Term.A(ProcLibCrashReportNames.CrashReport))
            ))
        );
        Term location = Map(
            (ProcLibCrashReportNames.Mfa, Term.Tuple(ProcLibAtoms.Module, Term.A(ProcLibCrashReportNames.CrashReport), Term.I(ProcLibCrashReportNames.CrashReportArity))),
            (ProcLibCrashReportNames.Line, Term.I(ProcLibCrashReportNames.PinnedLogInvocationLine)),
            (ProcLibCrashReportNames.File, Term.String(ProcLibCrashReportNames.OriginalFile))
        );

        // The previous call graph may now be garbage. Sweep before adding
        // slabs when another similarly sized graph would exhaust free space.
        if (context.LastReportArgumentWords > heap.FreeWords)
            await context.Runtime.CollectManagedPressure(context);
        long occupied = heap.CapacityWords - heap.FreeWords;
        using var payload = heap.Enter();
        payload.Retain(message);
        saved.Dispose();

        Term result;
        using (var arguments = heap.Enter())
        {
            // The process owns the call graph while filters run. Publish the
            // portable values because a host filter may outlive this process.
            arguments.Retain(Term.Tuple(location, ProcLibCrashReportAtoms.Error, metadata));
            context.LastReportArgumentWords = heap.CapacityWords - heap.FreeWords - occupied;
            await context.ReduceAsync();
            result = await context.Runtime.Modules.Call(
                context,
                ProcLibCrashReportNames.Logger,
                ProcLibCrashReportNames.MacroLog,
                location,
                ProcLibCrashReportAtoms.Error,
                message,
                metadata
            );
        }
        // Retire the logger metadata first. The report still owns the trace
        // needed by exit_p across this safe point, including scheduler yields.
        if (heap.CapacityWords > before)
            await context.Runtime.CollectManagedPressure(context);

        return result;
    }

    internal static bool IsSuppressed(string exceptionClass, Term reason)
        => exceptionClass == ErlangExceptionClasses.Exit &&
            (reason.Equals(ProcLibCrashReportAtoms.Normal) || reason.Equals(ProcLibCrashReportAtoms.Shutdown) ||
             reason is TupleTerm { Items: [Atom { Name: ProcLibCrashReportNames.Shutdown }, _] });

    private static MapTerm Map(params (string Key, Term Value)[] entries)
        => new(entries.Select(entry => new KeyValuePair<Term, Term>(Term.A(entry.Key), entry.Value)));
}
