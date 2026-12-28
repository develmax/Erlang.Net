namespace Erlang;

internal sealed class BeamSavedTrace
{
    private readonly ProcessTraceBuffer? buffer;
    private readonly Term? ready;

    internal BeamSavedTrace(ErlangException captured, ProcessTermFrame? owner, ProcessContext context)
    {
        if (!captured.ExplicitStackTrace && !captured.AutomaticStackTraceCaptured)
            throw new InvalidDataException(BeamRegisterProtocolNames.Trace);
        Reason = captured.Reason;
        if (owner is not null && (!captured.ExplicitStackTrace || captured.HasErrorArguments))
            buffer = ProcessTraceBuffer.TrySave(owner, captured, context);
        ExceptionClass = buffer?.ExceptionClass ?? captured.ExceptionClass;
        if (buffer is null)
            ready = captured.StackTraceTerm;
        ExplicitStackTrace = captured.ExplicitStackTrace;
        AutomaticStackTraceCaptured = captured.AutomaticStackTraceCaptured;
    }

    internal string ExceptionClass { get; }
    internal Term Reason { get; }
    internal Term StackTraceTerm => ready ?? buffer!.Build();

    internal Term RootGraph() => Term.Tuple(Reason, ready ?? buffer!.RootGraph());

    internal bool ExplicitStackTrace { get; }
    internal bool AutomaticStackTraceCaptured { get; }
}
