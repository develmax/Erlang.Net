namespace Erlang;

internal static class SeqTraceSource
{
    private const string File = "seq_trace.erl";
    internal const string SetToken2 = "set_token2";
    internal const string DecodeFlags = "decode_flags";
    internal const int TokenClause = 426;
    internal const int ClearToken = 427;
    internal const int Decode = 429;
    internal const int SetComponent = 496;
    internal const int GetToken = 507;
    internal const int GetComponent = 517;
    internal const int Print = 528;
    internal const int InvalidLabel = 540;
    internal const int PrintLabel = 542;
    internal const int Reset = 554;
    internal const int ModuleLoaded = 574;
    internal const int Probe = 576;
    internal const int SetModule = 580;
    internal const int SetTracer = 582;
    internal const int GetTracer = 592;
    internal const int WriteComponent = 601;
    internal const int FirstFlag = 607;

    internal static IDisposable Scope(
        ProcessContext context,
        string function,
        int arity,
        int line
    )
        => context.EnterGeneratedFunction(
            SeqTraceModule.Name,
            function,
            arity,
            Term.List(
                Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(File)),
                Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(line))
            ),
            new object()
        );

    internal static ErlangException Error(
        ProcessContext context,
        string function,
        int line,
        string reason,
        params Term[] arguments
    )
    {
        using var frame = Scope(
            context,
            function,
            arguments.Length,
            line
        );

        return new ErlangException(reason)
            .WithCapturedStack(context.CaptureErrorStack(Term.List(arguments), null));
    }
}
