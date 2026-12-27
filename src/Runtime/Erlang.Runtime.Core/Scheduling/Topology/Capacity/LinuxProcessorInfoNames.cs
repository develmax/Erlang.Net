namespace Erlang;

internal static class LinuxProcessorInfoNames
{
    internal const string Present = "/sys/devices/system/cpu/present";
    internal const string Possible = "/sys/devices/system/cpu/possible";
    internal const string Online = "/sys/devices/system/cpu/online";
    internal const string Status = "/proc/self/status";
    internal const string Allowed = "Cpus_allowed_list:";
    internal const string Groups = "/proc/self/cgroup";
    internal const string Mounts = "/proc/self/mountinfo";
    internal const string Cgroup = "cgroup";
    internal const string Cgroup2 = "cgroup2";
    internal const string Controller = "cpu";
    internal const string Controllers = "/cgroup.controllers";
    internal const string Maximum = "/cpu.max";
    internal const string Unlimited = "max";
    internal const string Quota = "/cpu.cfs_quota_us";
    internal const string Period = "/cpu.cfs_period_us";
    internal const int ChildFields = 3;
    internal const int MountRoot = 3;
    internal const int MountTarget = 4;
    internal const int MountOptions = 5;
    internal const int FileSystemType = 1;
    internal const int SuperOptions = 3;
}
