namespace Erlang;

public static class ProcessTraceNames
{
    public const string Configure = "trace";
    public const string Info = "trace_info";
    public const string Pattern = "trace_pattern";
    public const string Delivered = "trace_delivered";
    public const string Message = "trace";
    public const string TimestampedMessage = "trace_ts";
    public const string Send = "send";
    public const string MissingSend = "send_to_non_existing_process";
    public const string Receive = "receive";
    public const string Timeout = "timeout";
    public const string Call = "call";
    public const string Return = "return_from";
    public const string Exception = "exception_from";
    public const string System = "system";
    public const string ClockService = "clock_service";
    public const string Arity = "arity";
    public const string Timestamp = "timestamp";
    public const string MonotonicTimestamp = "monotonic_timestamp";
    public const string StrictMonotonicTimestamp = "strict_monotonic_timestamp";
    public const string Tracer = "tracer";
    public const string Flags = "flags";
    public const string Traced = "traced";
    public const string MatchSpec = "match_spec";
    public const string Global = "global";
    internal const string Local = "local";
    public const string All = "all";
    public const string Existing = "existing";
    public const string ExistingProcesses = "existing_processes";
    internal const string New = "new";
    internal const string NewProcesses = "new_processes";
    public const string Processes = "processes";
    public const string Wildcard = "_";
    public const string Undefined = "undefined";
    public const string Cause = "cause";
    public const string BadOption = "badopt";
    public const string ErrorModule = "module";
    public const string ErrorFormatter = "erl_erts_errors";
}
