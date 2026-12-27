namespace Erlang.Tests;

internal static class ProcessorCapacityTestNames
{
    private const string Prefix = "runtime/processor-capacity/";
    internal const string Read = Prefix + "real-queries-independent-of-online-schedulers";
    internal const string Windows = Prefix + "windows-dword-affinity-and-group";
    internal const string Linux = Prefix + "linux-cpuset-and-missing-files";
    internal const string Groups = Prefix + "linux-cgroup-v1-v2-and-quotas";
    internal const string Failure = "Processor capacity observation mismatch";
    internal const string Allowed = "Cpus_allowed_list:\t0-2,4,64-66\n";
    internal const string V1 = "7:cpuacct,cpu:/container\n";
    internal const string V2 = "0::/container\n";
    internal const string Mount = "12 0 0:17 / /test/cpu rw - cgroup cgroup rw,cpu,cpuacct\n";
    internal const string NestedMount = "12 0 0:17 /container /test/cpu rw - cgroup cgroup rw,cpu,cpuacct\n";
    internal const string UnifiedMount = "23 0 0:18 / /test/unified rw shared:1 - cgroup2 cgroup rw\n";
    internal const string Controller = "/test/unified/container/cgroup.controllers";
    internal const string Maximum = "/test/unified/container/cpu.max";
    internal const string Quota = "/test/cpu/container/cpu.cfs_quota_us";
    internal const string Period = "/test/cpu/container/cpu.cfs_period_us";
    internal const string NestedQuota = "/test/cpu/cpu.cfs_quota_us";
    internal const string NestedPeriod = "/test/cpu/cpu.cfs_period_us";
}
