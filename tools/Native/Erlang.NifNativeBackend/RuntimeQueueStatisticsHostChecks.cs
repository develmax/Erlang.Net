namespace Erlang.NifNativeBackend;

internal static class RuntimeQueueStatisticsHostChecks
{
    internal static void HeldDirtyQueues(ProcessContext context)
    {
        var owner = new DirtyNativeOwner();
        using var cpuEntered = new ManualResetEventSlim();
        using var ioEntered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var outcomes = new List<Task<Term>>();
        try
        {
            Task<Term> Enqueue(DirtyNativeKind kind, ManualResetEventSlim? entered) => owner.Enqueue(
                context,
                kind,
                RuntimeQueueStatisticsHostNames.Module,
                RuntimeQueueStatisticsHostNames.Function,
                [],
                (_, _) =>
                {
                    entered?.Set();
                    Require(release.Wait(RuntimeQueueStatisticsHostNames.Timeout));

                    return Nil.Value;
                }
            );
            outcomes.Add(Enqueue(DirtyNativeKind.Cpu, cpuEntered));
            outcomes.Add(Enqueue(DirtyNativeKind.Io, ioEntered));
            Require(cpuEntered.Wait(RuntimeQueueStatisticsHostNames.Timeout));
            Require(ioEntered.Wait(RuntimeQueueStatisticsHostNames.Timeout));
            outcomes.Add(Enqueue(DirtyNativeKind.Cpu, null));
            outcomes.Add(Enqueue(DirtyNativeKind.Io, null));
            Require(owner.QueueLengths504(false) == (1, 1));
            Require(owner.QueueLengths504(true) == (2, 2));

            var queued = owner.QueueLengths504(false);
            var active = owner.QueueLengths504(true);
            long[] normals = [3, 5];
            Check(
                RuntimeStatisticsNames.RunQueue,
                normals,
                queued,
                Term.I(9)
            );
            Check(
                RuntimeStatisticsNames.TotalRunQueueLengths,
                normals,
                queued,
                Term.I(9)
            );
            Check(
                RuntimeStatisticsNames.TotalRunQueueLengthsAll,
                normals,
                queued,
                Term.I(10)
            );
            Check(
                RuntimeStatisticsNames.TotalActiveTasks,
                normals,
                active,
                Term.I(10)
            );
            Check(
                RuntimeStatisticsNames.TotalActiveTasksAll,
                normals,
                active,
                Term.I(12)
            );
            Check(
                RuntimeStatisticsNames.RunQueueLengths,
                normals,
                queued,
                Cons.From([Term.I(3), Term.I(5), Term.I(1)])
            );
            Check(
                RuntimeStatisticsNames.RunQueueLengthsAll,
                normals,
                queued,
                Cons.From([Term.I(3), Term.I(5), Term.I(1), Term.I(1)])
            );
            Check(
                RuntimeStatisticsNames.ActiveTasks,
                normals,
                active,
                Cons.From([Term.I(3), Term.I(5), Term.I(2)])
            );
            Check(
                RuntimeStatisticsNames.ActiveTasksAll,
                normals,
                active,
                Cons.From([Term.I(3), Term.I(5), Term.I(2), Term.I(2)])
            );
            Check(
                RuntimeStatisticsNames.RunQueues,
                normals,
                queued,
                Term.Tuple(
                    Term.I(3),
                    Term.I(5),
                    Term.I(1),
                    Term.I(1)
                )
            );

            release.Set();
            Task.WhenAll(outcomes).WaitAsync(RuntimeQueueStatisticsHostNames.Timeout).GetAwaiter().GetResult();
            owner.BeginClose().WaitAsync(RuntimeQueueStatisticsHostNames.Timeout).GetAwaiter().GetResult();
            Require(owner.QueueLengths504(false) == (0, 0));
            Require(owner.QueueLengths504(true) == (0, 0));
        }
        finally
        {
            release.Set();
            // Join actual finite bodies before disposing their synchronization state.
            owner.BeginClose().GetAwaiter().GetResult();
        }
    }

    private static void Check(
        string key,
        long[] normal,
        (long Cpu, long Io) dirty,
        Term expected
    )
    {
        Require(RuntimeSchedulerStatistics.IsQueue(key));
        Require(RuntimeSchedulerStatistics.Format(
            key,
            normal,
            dirty.Cpu,
            dirty.Io
        ).Equals(expected));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(RuntimeQueueStatisticsHostNames.Failure);
    }
}
