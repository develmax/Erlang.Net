namespace Erlang.Tests;

internal static class TraceControlWordTestNames
{
    internal const string Prefix = "runtime/trace-control-word/";
    internal const string Boundary = Prefix + "unsigned-bounds-and-badopt";
    internal const string Concurrent = Prefix + "atomic-exchange-and-vm-isolation";
    internal const string Trial = Prefix + "match-spec-test-has-no-side-effects";
    internal const string Live = Prefix + "trace-guard-and-live-actions";
    internal const string Selector = "trace_control_word";
    internal const string Unknown = "unknown_control";
    internal const string Scheduling = "scheduling_statistics";
    internal const string TimeOffset = "time_offset";
    internal const string Get = "get_tcw";
    internal const string Set = "set_tcw";
    internal const string GuardError = "Function set_tcw/1 cannot be called in this context.";
    internal const string ExactEqual = "=:=";
    internal const string Greater = ">";
    internal const string Add = "+";
    internal const string Module = "control_word_host";
    internal const string Function = "echo";
    internal const string Failed = "Unexpected trace control word or trace event.";
    internal const int Writers = 32;
    internal const int Initial = 17;
    internal const long High = 1L << 31;
}
