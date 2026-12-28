using System.Globalization;
using static Erlang.LinuxProcessorInfoNames;

namespace Erlang;

internal static class LinuxProcessorInfo
{
    internal static ProcessorCapacity Read() => Read(ReadFile);

    private static string? ReadFile(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    internal static ProcessorCapacity Read(Func<string, string?> read)
    {
        int configured = CountProcessors(read(Present));
        if (configured == 0) configured = CountProcessors(read(Possible));
        int online = CountProcessors(read(Online));
        if (configured == 0) configured = online;
        online = Math.Min(online, configured);
        string? allowed = read(Status)?.Split('\n').FirstOrDefault(line => line.StartsWith(Allowed, StringComparison.Ordinal));
        int available = CountProcessors(allowed?[Allowed.Length..]);
        if (available == 0 || available > online) available = online;

        return new ProcessorCapacity(
            configured,
            online,
            available,
            ReadQuota(read, online)
        );
    }

    private static int CountProcessors(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        int previous = -1;
        long count = 0;
        foreach (string segment in text.Trim().Split(','))
        {
            int separator = segment.IndexOf('-');
            ReadOnlySpan<char> first = separator < 0 ? segment : segment.AsSpan(0, separator);
            if (!int.TryParse(
                first,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out int low
            ) || low <= previous)
                return 0;
            int high = low;
            if (separator >= 0 && (!int.TryParse(
                segment.AsSpan(separator + 1),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out high
            ) || high < low))
                return 0;
            count += (long)high - low + 1;
            previous = high;
        }

        return count <= int.MaxValue ? (int)count : 0;
    }

    private static bool SafePath(string path)
        => path.StartsWith('/') && !path.Contains('\\') && !path.Split('/').Any(part => part is "." or "..");

    // The CPU controller can be in a legacy hierarchy even when a unified
    // hierarchy is present. Resolve membership before looking up the mount.
    private static (string? FileSystem, string? Child) CpuGroup(string groups)
    {
        string? unified = null;
        foreach (string row in groups.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = row.Split(':', ChildFields);
            if (fields.Length != ChildFields || !SafePath(fields[2])) continue;
            if (fields[1].Split(',').Contains(Controller, StringComparer.Ordinal)) return (Cgroup, fields[2]);
            if (fields[1].Length == 0) unified = fields[2];
        }

        return unified is null ? default : (Cgroup2, unified);
    }

    private static int ReadQuota(Func<string, string?> read, int online)
    {
        if (online == 0 || read(Groups) is not { } groups) return 0;
        var (type, child) = CpuGroup(groups);
        if (child is null || read(Mounts) is not { } mounts) return 0;
        foreach (string line in mounts.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int separator = Array.IndexOf(parts, "-");
            if (separator <= MountOptions || separator + SuperOptions >= parts.Length
                || parts[separator + FileSystemType] != type || !SafePath(parts[MountTarget]))
                continue;
            string mount = parts[MountTarget].TrimEnd('/');
            if (type == Cgroup)
            {
                if (!parts[separator + SuperOptions].Split(',').Contains(Controller, StringComparer.Ordinal)) continue;
                string directory = parts[MountRoot] == child ? mount : mount + child.TrimEnd('/');

                return Calculate(online, read(directory + Quota), read(directory + Period));
            }
            string group = mount + child.TrimEnd('/');
            if (read(group + Controllers)?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Contains(Controller, StringComparer.Ordinal) != true) continue;
            string[]? values = read(group + Maximum)?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (values is not [var quota, var period]) return 0;

            return Calculate(online, quota, period);
        }

        return 0;
    }

    private static int Calculate(int online, string? quota, string? period)
    {
        if (!long.TryParse(
            period,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out long duration
        )) return 0;
        if (quota == Unlimited) return online;
        if (!long.TryParse(
            quota,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out long maximum
        )) return 0;

        // erl_misc_utils.c:1259-1274 truncates fractional quotas, with a
        // minimum of one CPU and an upper bound of the online count.
        return duration > 0 && maximum > 0 ? (int)Math.Clamp(maximum / duration, 1L, online) : online;
    }
}
