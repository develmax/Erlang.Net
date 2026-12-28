using static Erlang.QueueCoreReverseParameters;

namespace Erlang;

internal static class QueueCoreReverse
{
    internal static ValueTask<Term> Run(
        ProcessContext context,
        Term list,
        string owner,
        int line,
        int ownerArity = 1,
        Term? initialTail = null,
        bool includeOwner = true
    ) => Execute(
        context,
        list,
        owner,
        line,
        ownerArity,
        initialTail,
        includeOwner,
        guestHeap: false
    );

    internal static ValueTask<Term> RunBif(ProcessContext context, Term list, Term tail)
        => Execute(
            context,
            list,
            ListModuleNames.Reverse,
            0,
            1,
            tail,
            includeOwner: false,
            guestHeap: context.InBeamExecution && context.VmStorageBackingEnabled
        );

    private static async ValueTask<Term> Execute(
        ProcessContext context,
        Term list,
        string owner,
        int line,
        int ownerArity,
        Term? initialTail,
        bool includeOwner,
        bool guestHeap
    )
    {
        Term tail = initialTail ?? Nil.Value;
        if (list is Nil)
            return tail;
        while (true)
        {
            await context.ChargeAsync(0);
            if (list is Cons && context.RemainingListTraversalReductions <= 0)
            {
                // A previous BIF can consume the last reduction without
                // yielding. Charging zero again would never advance the list.
                await context.BumpReductionsAsync(ProcessSchedulingLimits.CooperativeSlice);
                continue;
            }
            var entry = new QueueCoreReverseEntry(list, tail, context.RemainingListTraversalReductions);
            long budget = entry.CellBudget;
            if (guestHeap && list is Cons)
            {
                // erl_bif_lists.c uses the young heap remaining under the
                // current stack. Exclude old-heap slack and BIF fragments.
                long words = context.TermHeap506.YoungFreeWords
                    - context.StackWords(BifContinuationWords)
                    - ProcessMemoryLayout.ReservedHeapWords;
                if (words > OnHeapThreshold)
                {
                    long remaining = (long)entry.Reductions * OnHeapCellsPerReduction;
                    // alloc_top < HEAP_LIMIT - 2 before each cons.
                    long capacity = Math.Min((words - 1) / WordsPerCell, remaining);
                    long copied = 0;
                    while (copied < capacity && list is Cons item)
                    {
                        await context.ChargeAsync(0);
                        tail = new Cons(item.Head, tail);
                        list = item.Tail;
                        copied++;
                    }
                    context.BumpBeamReductions((int)(copied / OnHeapCellsPerReduction));
                    if (list is Nil) return tail;
                    if (list is Cons && remaining - copied <= OnHeapCellsPerReduction)
                    {
                        await context.BumpReductionsAsync(ProcessSchedulingLimits.CooperativeSlice);
                        continue;
                    }
                    budget = (long)context.RemainingListTraversalReductions * CellsPerReduction;
                    // The allocation fallback below shares the original
                    // BIF entry for errors. Only a trap resets those args.
                }
            }
            Term lookahead = list;
            long cells = 0;
            while (cells < budget && lookahead is Cons cell)
            {
                await context.ChargeAsync(0);
                lookahead = cell.Tail;
                cells++;
            }
            int cost = (int)(cells / CellsPerReduction);
            if (guestHeap) context.BumpBeamReductions(cost);
            else await context.ChargeAsync(cost);
            if (lookahead is not (Cons or Nil))
            {
                throw QueueCoreTrace.Dependency(
                    context,
                    ListModuleNames.Module,
                    ListModuleNames.Reverse,
                    [entry.List, entry.Tail],
                    owner,
                    line,
                    ownerArity,
                    includeOwner
                );
            }
            for (long copied = 0; copied < cells; copied++)
            {
                await context.ChargeAsync(0);
                var cell = (Cons)list;
                tail = new Cons(cell.Head, tail);
                list = cell.Tail;
            }
            if (list is Nil)
                return tail;
        }
    }
}
