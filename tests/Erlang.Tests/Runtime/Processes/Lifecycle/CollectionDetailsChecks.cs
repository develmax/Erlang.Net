namespace Erlang.Tests;

internal static class CollectionDetailsChecks
{
    private static readonly string[] Names =
    [
        "old_heap_block_size", "heap_block_size", "mbuf_size", "recent_size", "stack_size",
        "old_heap_size", "heap_size", "bin_vheap_size", "bin_vheap_block_size",
        "bin_old_vheap_size", "bin_old_vheap_block_size"
    ];

    // OTP 29.2.1, part-2712/otp.txt. Four binary counters per request, six requests per actor.
    private static readonly Dictionary<int, int[]> Reference = new()
    {
        [0] = [0, 46422, 0, 46422, 0, 46422, 0, 46422, 0, 46422, 0, 46422, 0, 46422, 0, 46422, 0, 46422, 0, 46422, 0, 46422, 0, 46422],
        [20000] = [20000, 46422, 0, 46422, 0, 46422, 20000, 46422, 20000, 46422, 20000, 46422, 0, 46422, 40000, 46422, 0, 46422, 40000, 46422, 0, 46422, 40000, 46422],
        [23210] = [23210, 46422, 0, 46422, 0, 46422, 23210, 46422, 23210, 46422, 23210, 46422, 0, 46422, 46420, 46422, 0, 46422, 46420, 46422, 0, 46422, 46420, 46422],
        [23211] = [23211, 46422, 0, 46422, 0, 46422, 23211, 46422, 23211, 46422, 23211, 46422, 0, 46422, 46422, 46422, 46422, 75110, 0, 46422, 0, 46422, 46422, 46422],
        [23212] = [23212, 46422, 0, 46422, 0, 46422, 23212, 46422, 23212, 46422, 23212, 46422, 0, 46422, 46424, 46422, 46424, 75110, 0, 46422, 0, 46422, 46424, 46422],
        [30000] = [30000, 46422, 0, 46422, 0, 46422, 30000, 46422, 30000, 46422, 30000, 46422, 0, 46422, 60000, 46422, 60000, 121527, 0, 46422, 0, 60763, 60000, 46422],
        [40000] = [40000, 75110, 0, 46422, 0, 46422, 40000, 46422, 40000, 75110, 40000, 46422, 0, 46422, 80000, 46422, 80000, 121527, 0, 46422, 0, 60763, 80000, 46422],
        [46421] = [46421, 75110, 0, 46422, 0, 46422, 46421, 46422, 46421, 75110, 46421, 46422, 0, 46422, 92842, 46422, 92842, 196630, 0, 46422, 0, 98315, 92842, 46422],
        [46422] = [46422, 75110, 0, 46422, 0, 46422, 46422, 46422, 92844, 196630, 0, 75110, 0, 98315, 92844, 75110, 92844, 159073, 0, 46422, 0, 79536, 92844, 46422],
        [46423] = [0, 46422, 46423, 46422, 46423, 75110, 0, 46422, 92846, 196630, 0, 75110, 0, 98315, 92846, 75110, 92846, 159073, 0, 46422, 0, 79536, 92846, 46422],
        [50000] = [0, 46422, 50000, 46422, 50000, 75110, 0, 46422, 100000, 196630, 0, 75110, 0, 98315, 100000, 75110, 100000, 159073, 0, 46422, 0, 79536, 100000, 46422],
        [75000] = [0, 60763, 75000, 46422, 75000, 159072, 0, 46422, 75000, 159072, 75000, 46422, 150000, 257378, 0, 121527, 0, 128689, 150000, 121527, 150000, 208218, 0, 60763],
        [131072] = [0, 98315, 131072, 46422, 131072, 257380, 0, 46422, 262144, 416440, 0, 196630, 0, 208220, 262144, 196630, 262144, 545102, 0, 98315, 0, 272551, 262144, 98315],
        [524288] = [0, 416441, 524288, 46422, 524288, 1090210, 0, 46422, 524288, 1090210, 524288, 46422, 1048576, 1763959, 0, 832883, 0, 881979, 1048576, 832883, 1048576, 1427042, 0, 416441],
    };

    internal static bool HasLayout(Term details)
    {
        var items = Cons.Items(details).ToArray();

        return items.Length == Names.Length && items.Select((item, i) =>
            item is TupleTerm { Items: [Atom name, Integer value] }
            && name.Name == Names[i] && value.Value >= 0).All(ok => ok);
    }

    internal static async Task Check(ProcessContext context, int words, int step)
    {
        Term key = Term.A("garbage_collection_info");
        var result = await context.Runtime.Modules.Call(
            context,
            "erlang",
            "process_info",
            context.Self,
            Term.List(
                key,
                Term.A("heap_size"),
                Term.A("stack_size"),
                Term.A("total_heap_size"),
                key
            )
        );
        var info = Cons.Items(result).Cast<TupleTerm>().ToArray();
        if (info.Length != 5 || !info[0].Equals(info[4]) || !HasLayout(info[0].Items[1]))
            throw new InvalidOperationException("Invalid GC detail keys or duplicate snapshot");
        var values = Cons.Items(info[0].Items[1]).Cast<TupleTerm>()
            .Select(pair => ((Integer)pair.Items[1]).Value).ToArray();
        var heap = values[0] + values[1];
        if (!info[1].Items[1].Equals(new Integer(values[1])) || !info[2].Items[1].Equals(new Integer(values[4]))
            || !info[3].Items[1].Equals(new Integer(heap + values[2]))
            || values[5] > values[0] || values[6] + values[4] > values[1] || values[3] > values[6])
            throw new InvalidOperationException("Inconsistent generation accounting");
        for (int i = 0; i < 4; i++)
        {
            int expected = Reference[words][(step - 1) * 4 + i];
            if (values[i + 7] != expected)
                throw new InvalidOperationException($"Words={words}, step={step}, {Names[i + 7]}={values[i + 7]}, expected={expected}");
        }
    }
}
