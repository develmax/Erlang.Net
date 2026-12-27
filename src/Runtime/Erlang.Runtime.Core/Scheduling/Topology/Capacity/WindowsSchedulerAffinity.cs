using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static Erlang.WindowsProcessorRelationship;

namespace Erlang;

[SupportedOSPlatform("windows")]
internal static class WindowsSchedulerAffinity
{
    [DllImport(ProcessorCapacityNames.WindowsLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetCurrentThread();

    [DllImport(ProcessorCapacityNames.WindowsLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nuint SetThreadAffinityMask(nint thread, nuint mask);

    [DllImport(ProcessorCapacityNames.WindowsLibrary, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern unsafe bool GetLogicalProcessorInformation(WindowsProcessorRelationship* data, ref uint bytes);

    private const int InsufficientBuffer = 122;
    private const int MaxAttempts = 4;

    internal static nuint SetCurrent(nuint mask) => SetThreadAffinityMask(GetCurrentThread(), mask);

    private static unsafe WindowsProcessorRelationship[] Read()
    {
        uint bytes = 0;
        if (GetLogicalProcessorInformation(null, ref bytes) || Marshal.GetLastPInvokeError() != InsufficientBuffer)
            return [];
        for (int i = 0; i < MaxAttempts; i++)
        {
            if (bytes == 0 || bytes % sizeof(WindowsProcessorRelationship) != 0) return [];
            var data = new WindowsProcessorRelationship[bytes / sizeof(WindowsProcessorRelationship)];
            fixed (WindowsProcessorRelationship* target = data)
            {
                if (GetLogicalProcessorInformation(target, ref bytes))
                    return data[..checked((int)(bytes / sizeof(WindowsProcessorRelationship)))];
                if (Marshal.GetLastPInvokeError() != InsufficientBuffer) return [];
            }
        }

        return [];
    }

    // Match the package and core numbering in erl_misc_utils.c read_topology.
    // A logical index is a position in a group mask, not an ordinal in the
    // filtered set of processors available to the current process.
    internal static Term Detect()
    {
        var data = Read();
        var nodes = data.Where(row => row.Kind == Numa).OrderBy(row => row.Node).ToArray();
        var packages = data.Where(row => row.Kind == Package).OrderBy(row => row.Mask).ToArray();
        var cores = data.Where(row => row.Kind == Core).OrderBy(row => row.Mask);
        var nextCore = new int[Math.Max(1, packages.Length)];
        var result = new List<CpuTopologyEntry>();
        nuint seen = 0;
        foreach (var core in cores)
        {
            int processor = packages.Length == 0 ? 0 : Array.FindIndex(packages, item => (item.Mask & core.Mask) == core.Mask);
            if (processor < 0 || core.Mask == 0 || (seen & core.Mask) != 0) return Term.A(ProcessRegistryAtoms.Undefined);
            seen |= core.Mask;
            int index = nextCore[processor]++;
            int thread = 0;
            for (int bit = 0; bit < nuint.Size * 8; bit++)
            {
                nuint flag = (nuint)1 << bit;
                if ((core.Mask & flag) == 0) continue;
                int node = nodes.Length == 0 ? 0 : Array.FindIndex(nodes, item => (item.Mask & flag) != 0);
                if (node < 0) return Term.A(ProcessRegistryAtoms.Undefined);
                result.Add(new(
                    nodes.Length == 0 ? 0 : nodes[node].Node,
                    processor,
                    CpuTopologyParameters.UnspecifiedIdentifier,
                    index,
                    thread++,
                    bit
                ));
            }
        }
        if (result.Count == 0) return Term.A(ProcessRegistryAtoms.Undefined);

        return CpuTopologyValidation.Read(Cons.From(result.Select(entry => entry.ToTerm())));
    }
}
