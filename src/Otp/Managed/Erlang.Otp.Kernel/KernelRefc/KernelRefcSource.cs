namespace Erlang;

internal static class KernelRefcSource
{
    private const string File = "kernel_refc.erl";
    internal const string Start = "do_start";
    internal const string Stop = "do_stop";
    internal const string Cleanup = "cleanup";
    internal const string Resource = "resource";
    internal const int Init = 52;
    internal const int InitResource = 53;
    internal const int CallStop = 58;
    internal const int CallStart = 61;
    internal const int MapCleanup = 75;
    internal const int StartCase = 92;
    internal const int Monitor = 94;
    internal const int Enable = 99;
    internal const int Increment = 103;
    internal const int StopCase = 107;
    internal const int Demonitor = 111;
    internal const int Remove = 112;
    internal const int Disable = 117;
    internal const int Decrement = 121;
    internal const int ContainsPid = 125;
    internal const int CleanupRemove = 127;
    internal const int CleanupDisable = 132;
    internal const int ResourceClause = 141;

    internal static IDisposable Scope(
        ProcessContext context,
        string function,
        int arity,
        int line
    )
        => context.EnterGeneratedFunction(
            KernelRefcModule.Name,
            function,
            arity,
            line == 0 ? Nil.Value : Term.List(
                Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(File)),
                Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(line))
            ),
            new object()
        );

    internal static ErlangException Clause(
        ProcessContext context,
        string function,
        int line,
        params Term[] arguments
    )
    {
        using var frame = Scope(
            context,
            function,
            arguments.Length,
            line
        );

        return new ErlangException(ErlangErrorReasons.FunctionClause)
            .WithCapturedStack(context.CaptureErrorStack(Term.List(arguments), null));
    }

    internal static ErlangException CounterError(
        ProcessContext context,
        string function,
        int line,
        string reason,
        Term value
    )
    {
        using var frame = Scope(
            context,
            function,
            3,
            line
        );

        return new ErlangException(Term.Tuple(Term.A(reason), value))
            .WithCapturedStack(context.CaptureErrorStack(Term.I(3), null));
    }
}
