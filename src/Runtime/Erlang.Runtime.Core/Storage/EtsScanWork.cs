namespace Erlang;

// A visit in erl_db_hash.c or erl_db_tree.c includes failed matches.
// The direct ordered-key lookup bypasses the traversal budget.
internal struct EtsScanWork(bool tree, bool bound, bool replacing = false)
{
    private int visited;
    private int replacements;

    internal readonly bool AtLimit => !bound && visited >= EtsCursorNames.ScanBudget;

    internal void Visit(bool replaced = false)
    {
        if (tree && bound) return;
        visited++;
        if (replaced) replacements++;
    }

    private readonly int Cost => replacing
        ? (int)Math.Min(EtsCursorNames.MaximumReplaceCost, (long)visited + replacements)
        : visited;

    internal readonly void Finish(ProcessContext context) => Charge(context, Cost);

    internal ValueTask Continue(ProcessContext context)
    {
        // A hash continuation consumes the remaining slice and carries the
        // cumulative number of replacements. Tree continuations charge the
        // visits and replacements in the last traversal only.
        int cost = tree ? Cost : ProcessSchedulingLimits.CooperativeSlice;
        visited = 0;
        if (tree) replacements = 0;

        return Pause(context, cost);
    }

    internal static void Charge(ProcessContext context, int cost)
    {
        if (cost > 0 && RuntimeActorExecutionTurn.IsOwnedBy(context))
            context.BumpBeamReductions(cost);
    }

    internal static async ValueTask Pause(ProcessContext context, int cost)
    {
        if (RuntimeActorExecutionTurn.IsOwnedBy(context))
            await context.TrapEtsTraversal(cost);
        else
            await Task.Yield();
    }
}
