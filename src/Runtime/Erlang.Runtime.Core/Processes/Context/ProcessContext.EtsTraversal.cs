namespace Erlang;

public sealed partial class ProcessContext
{
    // A BIF trap switches processes even when BUMP_REDS left some budget
    // unused. The next traversal starts with a fresh reduction slice. Do
    // not charge the unused tail as work or yield twice on saturation.
    internal async ValueTask TrapEtsTraversal(int cost)
    {
        await BumpReductionsAsync(cost);
        if (cost == 0 || reductions != 0)
            await YieldCharged156();
    }
}
