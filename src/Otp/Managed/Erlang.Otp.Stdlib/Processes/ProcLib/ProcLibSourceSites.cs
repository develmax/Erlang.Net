namespace Erlang.Otp;

// Source positions in the pinned OTP 29.2.1 stdlib proc_lib.erl.
// The validation macro and the subsequent spawn have distinct call sites.
internal static class ProcLibSourceSites
{
    internal static readonly Term Callback = Location(317);
    internal static readonly Term InitialApply = Location(333);
    internal static readonly Term Wake = Location(344);
    internal static readonly Term Fun = Location(246);
    internal static readonly Term Mfa = Location(269);
    internal static readonly Term Sync = Location(441);
    internal static readonly Term SyncMonitor = Location(588);
    internal static readonly Term SendAck = Location(676);
    internal static readonly Term AckParent = Location(687);
    internal static readonly Term SendNack = Location(736);
    internal static readonly Term Failed = Location(737);
    internal static readonly Term FailedError = Location(739);
    internal static readonly Term FailedExit = Location(741);
    internal static readonly Term FailedThrow = Location(743);
    internal static readonly Term FailedRaise = Location(745);
    internal static readonly Term NackParent = Location(757);
    private static readonly Term[] Checks = [Location(435), Location(512), Location(578)];
    private static readonly Term[] Calls = [Location(436), Location(514), Location(580)];

    internal static Term Validation(bool link, bool monitor) => Checks[link ? 1 : monitor ? 2 : 0];

    internal static Term Start(bool link, bool monitor) => Calls[link ? 1 : monitor ? 2 : 0];

    // A local tail call replaces the active wrapper. A host request to an
    // internal wait helper does not create a new guest call stack.
    internal static IDisposable? TailCall(ProcessContext context, string function, int arity)
        => context.CaptureExecutionChain() is { SourceWrapper: true, Module: ProcLibNames.Module }
            ? context.EnterSourceWrapperBody(ProcLibNames.Module, function, arity)
            : null;

    // A failed guard points at the function head and keeps all arguments,
    // including the node, timeout and options removed before child setup.
    internal static ErlangException FunctionClause(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        var error = new ErlangException(ErlangErrorReasons.FunctionClause);
        int line = (context.CurrentFunction, arguments.Count) switch
        {
            (ProcLibNames.Spawn, 1) => 151,
            (ProcLibNames.Spawn, 2) => 192,
            (ProcLibNames.Spawn, 3) => 162,
            (ProcLibNames.Spawn, 4) => 207,
            (ProcLibNames.SpawnLink, 1) => 171,
            (ProcLibNames.SpawnLink, 2) => 217,
            (ProcLibNames.SpawnLink, 3) => 182,
            (ProcLibNames.SpawnLink, 4) => 233,
            (ProcLibOptionNames.SpawnOpt, 2) => 243,
            (ProcLibOptionNames.SpawnOpt, 3) => 254,
            (ProcLibOptionNames.SpawnOpt, 4) => 266,
            (ProcLibOptionNames.SpawnOpt, 5) => 283,
            (ProcLibLifecycleNames.Hibernate, 3) => 306,
            (ProcLibNames.Initializer, 3) => 312,
            (ProcLibNames.Initializer, 5) => 326,
            (ProcLibLifecycleNames.WakeUp, 3) => 342,
            (ProcLibStartupNames.Start, 3) => 378,
            (ProcLibStartupNames.Start, 4) => 389,
            (ProcLibStartupNames.Start, 5) => 434,
            (ProcLibStartupNames.StartLink, 3) => 464,
            (ProcLibStartupNames.StartLink, 4) => 475,
            (ProcLibStartupNames.StartLink, 5) => 511,
            (ProcLibOptionNames.StartMonitor, 3) => 526,
            (ProcLibOptionNames.StartMonitor, 4) => 539,
            (ProcLibOptionNames.StartMonitor, 5) => 575,
            _ => 0
        };
        if (line == 0) return error;
        using var source = context.EnterSourceCallSite(ProcLibNames.Module, Location(line));

        return source is null ? error : context.CaptureSourceFailure(error, arguments);
    }

    private static Term Location(int line) => Term.List(
        Term.Tuple(Term.A("file"), Term.String("proc_lib.erl")),
        Term.Tuple(Term.A("line"), Term.I(line))
    );
}
