using static Erlang.SchedulerCpuBindingNames;

namespace Erlang;

// The topology is already checked and sorted by processor, node, core,
// thread. ERTS renumbers sparse ids within parents before sorting them.
internal static class SchedulerBindingOrder
{
    internal static int[] Select(Term topology, string order, nuint mask)
    {
        if (order == Unbound) return [];
        bool flatten = order is ThreadNoNodeProcessorSpread or NoNodeProcessorSpread or NoNodeThreadSpread;
        var cpus = Normalize(Cons.Items(topology).Select(CpuTopologyEntry.Read), flatten);

        return cpus.OrderBy(row => Key(row, order))
            .Where(row => (uint)row.Logical < nuint.Size * 8 && (mask & ((nuint)1 << row.Logical)) != 0)
            .Select(row => row.Logical).ToArray();
    }

    private static (int, int, int, int, int) Key(CpuTopologyEntry row, string order) => order switch
    {
        Spread => (row.Thread, row.Core, row.ProcessorNode, row.Processor, row.Node),
        ProcessorSpread => (row.Thread, row.ProcessorNode, row.Core, row.Node, row.Processor),
        ThreadSpread => (row.Thread, row.Node, row.Processor, row.ProcessorNode, row.Core),
        ThreadNoNodeProcessorSpread => (row.Thread, row.Node, row.Core, row.Processor, 0),
        NoNodeProcessorSpread => (row.Node, row.Thread, row.Core, row.Processor, 0),
        NoNodeThreadSpread => (row.Node, row.Thread, row.Processor, row.Core, 0),
        NoSpread => (row.Node, row.Processor, row.ProcessorNode, row.Core, row.Thread),
        _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
    };

    private static IEnumerable<CpuTopologyEntry> Normalize(IEnumerable<CpuTopologyEntry> entries, bool flatten)
    {
        int node = -1, processor = -1, subnode = -1, core = -1, thread = -1;
        int lastNode = -1, lastProcessor = -1, lastSubnode = -1, lastCore = -1, lastThread = -1;
        int mapped = -1;
        foreach (var entry in entries)
        {
            if ((!flatten || entry.Node >= 0) && entry.Node != lastNode)
            {
                lastNode = entry.Node;
                lastProcessor = processor = lastCore = core = lastThread = thread = -1;
                if (!flatten) lastSubnode = subnode = -1;
                if (flatten || entry.Node >= 0) node++;
            }
            if (entry.Processor != lastProcessor)
            {
                lastProcessor = entry.Processor;
                if (!flatten) mapped = lastSubnode = subnode = -1;
                lastCore = core = lastThread = thread = -1;
                processor++;
            }
            if (flatten && entry.ProcessorNode < 0)
                lastSubnode = -1;
            else if (entry.ProcessorNode != lastSubnode)
            {
                lastSubnode = entry.ProcessorNode;
                lastCore = core = lastThread = thread = -1;
                mapped = ++node;
                subnode = flatten ? node : subnode + 1;
            }
            if (entry.Core != lastCore)
            {
                lastCore = entry.Core;
                lastThread = thread = -1;
                core++;
            }
            if (entry.Thread != lastThread)
                lastThread = ++thread;

            yield return new(
                !flatten && mapped >= 0 ? mapped : flatten && entry.Node < 0 && entry.ProcessorNode < 0 ? -1 : node,
                processor,
                Math.Max(0, subnode),
                core,
                thread,
                entry.Logical
            );
        }
    }
}
