namespace Erlang;

// OTP-29.2.1 erl_db.c and the generated yielding list driver. Validation
// can trap before the driver chooses direct insertion or a copied list.
internal struct EtsInsertWork
{
    private const int IterationsPerReduction = 8;
    private const int FullBudget = ProcessSchedulingLimits.CooperativeSlice * IterationsPerReduction;
    private readonly int batch;
    private readonly bool copied;
    private int budget;
    private long iterations;
    private long pauses;

    internal EtsInsertWork(
        ProcessContext context,
        int count,
        EtsCoreTableKind kind,
        int validated
    )
    {
        // A tuple and a singleton list go straight to db_put.
        if (count < 2) return;
        batch = count;
        iterations = validated;
        budget = Available(context);
        copied = kind == EtsCoreTableKind.Bag || count > budget - validated;
    }

    internal static int Available(ProcessContext context)
        => RuntimeActorExecutionTurn.IsOwnedBy(context)
            ? Math.Max(0, context.RemainingListTraversalReductions) * IterationsPerReduction
            : int.MaxValue;

    internal static RuntimeEtsCoreFailure Invalid(ProcessContext context, int visited)
    {
        EtsScanWork.Charge(context, visited / IterationsPerReduction);

        return new(RuntimeEtsCoreCause.BadObject);
    }

    internal bool PauseBeforeCopy()
    {
        if (!copied || ++iterations < budget) return false;
        budget = FullBudget;
        iterations = 0;

        return true;
    }

    internal void CheckMember()
    {
        if (batch != 0) Steps(1);
    }

    internal void Reject()
    {
        // A blocked insert_new discards every prepared dbterm.
        if (copied) Steps(batch);
    }

    private void Steps(int count)
    {
        iterations += count;
        if (!copied || iterations < budget) return;
        long remaining = iterations - budget;
        pauses += 1 + remaining / FullBudget;
        budget = FullBudget;
        iterations = remaining % FullBudget;
    }

    internal void Put(int rejectedCandidates)
    {
        if (batch == 0)
        {
            iterations += rejectedCandidates;

            return;
        }

        // One loop step, then a single YCF_CONSUME_REDS for db_put. That
        // decrement can overshoot. The next slice starts with a full budget.
        Steps(1);
        iterations += 1L + rejectedCandidates;
        if (!copied || iterations < budget) return;
        pauses++;
        budget = FullBudget;
        iterations = 0;
    }

    internal readonly async ValueTask Finish(ProcessContext context)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(context)) return;
        // Never suspend inside an atomic table update. Release staged or
        // retired objects before handing the actor back to the scheduler.
        for (long i = 0; i < pauses; i++)
            await EtsScanWork.Pause(context, ProcessSchedulingLimits.CooperativeSlice);
        int cost = (int)Math.Min(iterations / IterationsPerReduction, ProcessSchedulingLimits.CooperativeSlice);
        EtsScanWork.Charge(context, cost);
    }
}
