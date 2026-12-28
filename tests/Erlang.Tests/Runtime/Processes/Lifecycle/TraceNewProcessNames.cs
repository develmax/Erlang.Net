namespace Erlang.Tests;

internal static class TraceNewProcessNames
{
    internal const string Test = "runtime/trace-new-processes-independent-admission-and-tracer-retirement";
    internal const string Failure = "Invalid process trace settings or event.";
    internal const string New = "new";
    internal const string NewProcesses = "new_processes";
    internal const string Session = "session";
    internal const string Any = "any";
    internal const string Create = "trace_session_create";
    internal const string Destroy = "trace_session_destroy";
    internal const string SessionName = "handoff";
    internal const string Worker = "trace_spawn_guest";
    internal const string Ping = "ping";
    internal const string Hello = "hello";
}
