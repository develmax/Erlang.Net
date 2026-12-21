namespace Erlang.Tests;

internal static class SuspensionAckAsyncNames
{
    internal const string Suspend = "suspend_process";
    internal const string Resume = "resume_process";
    internal const string Asynchronous = "asynchronous";
    internal const string Suspended = "suspended";
    internal const string Exited = "exited";
    internal const string True = "true";
    internal const string TargetExit = "suspension_ack172_target_exit";
    internal const string Heap = "TermHeap506";
    internal const string Collect = "CollectGeneration508";
    internal const int Ack = 0, RequesterDeath = 1, TargetDeath = 2, VmDispose = 3;
    internal const int TagIndex = 0, StatusIndex = 1, AckArity = 2, SentinelIndex = 0;
    internal const ushort FullSweep = 0;
    internal const int NotDestroyed = 0, DestroyedOnce = 1;
    internal const string BadArgument = "badarg";
    internal const string System = "system";
    internal const string Undefined = "undefined";
    internal const string TracePattern = "trace_pattern";
    internal const string TraceConfigure = "trace";
    internal const string TraceReceive = "receive";
    internal const string Tracer = "tracer";
    internal const string Wildcard = "_";
    internal const string Message = "message";
    internal const string Whole = "$_";
    internal const string MissingTag = "ack173_missing_tag";
    internal const string LiveTag = "ack173_live_tag";
}
