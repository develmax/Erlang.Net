namespace Erlang.Tests;

internal static class ProcLibQueuedHibernateNames
{
    internal const string Test = "runtime/proc-lib-hibernate-preserves-queued-messages-and-minor-count";
    internal const string Failure = "Queued or dormant hibernation changed the wrong generation.";
    internal const string Worker = "proc_lib_queued_sleep";
    internal const string Awake = "awake";
    internal const string Sentinel = "sentinel";
    internal const string Get = "get";
    internal const string Collection = "garbage_collection";
    internal const string Minor = "minor_gcs";
    internal const string Messages = "messages";
}
