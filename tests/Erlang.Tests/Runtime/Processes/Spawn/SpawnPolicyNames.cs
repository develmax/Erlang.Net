namespace Erlang.Tests;

internal static class SpawnPolicyNames
{
    internal const string PhysicalCase = "runtime/spawn-policy/live-vheap-mask-all-local-arities";
    internal const string MetadataCase = "runtime/spawn-policy/options-before-mfa-and-wrapper-locations";
    internal const string ConcurrentCase = "runtime/spawn-policy/minimum-admission-and-alias-reservation";
    internal const string WorkerModule = "spawn_policy";
    internal const string Worker = "worker";
    internal const string MakeFun = "make_fun";
    internal const string Parent = "parent";
    internal const string Stop = "stop";
    internal const string Scheduler = "scheduler";
    internal const string Sweep = "fullsweep_after";
    internal const string Queue = "message_queue_data";
    internal const string OffHeap = "off_heap";
    internal const string Down = "DOWN";
    internal const string Process = "process";
    internal const string Alias = "alias";
    internal const string Explicit = "explicit_unalias";
    internal const string Unalias = "unalias";
    internal const string Aliases = "aliases";
    internal const string File = "file";
    internal const string Source = "erlang.erl";
    internal const string Line = "line";
    internal const string Apply = "apply";
    internal const string Invalid = "bad";
    internal const string Failure = "The child policy, spawn exception, monitor or alias differs from the launch contract.";
}
