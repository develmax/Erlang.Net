namespace Erlang;

internal sealed partial class DirtyNativeOwner
{
    private readonly object gate = new();
    internal RuntimeMicrostateAccounting? Microstates { get; }
    private readonly DirtyNativeWorker cpu;
    private readonly DirtyNativeWorker io;
    private readonly DirtyNativeWorker[] ioWorkers522;
    private readonly DirtyNativeWorker[] workers522;
    private readonly Task quiescence522;
    private readonly List<Exception> retirementErrors522;
    internal int IoWorkerCount522 => ioWorkers522.Length;
    private readonly HashSet<DirtyNativeInvocation> invocations = new();
    private bool started, closed;
    internal Task Completion { get; }

    internal void EnsureStarted()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, DirtyNativeNames.Closed);
            StartLocked();
        }
    }

    private void StartLocked()
    {
        if (started) return;
        try
        {
            foreach (DirtyNativeWorker worker in workers522)
                worker.StartLocked();
            started = true;
        }
        catch (Exception startup)
        {
            // Retain a real partial Thread.Start failure until the owned joins settle.
            retirementErrors522.Add(startup);
            closed = true;
            foreach (DirtyNativeWorker worker in workers522)
                worker.CloseLocked();
            throw;
        }
    }

    internal DirtyNativeOwner() : this(DirtyNativePoolParameters.DefaultIoWorkers)
    {
    }

    internal DirtyNativeOwner(int ioWorkerCount, RuntimeMicrostateAccounting? microstates = null)
        : this(ioWorkerCount, microstates, null)
    {
    }

    internal DirtyNativeOwner(int ioWorkerCount, RuntimeMicrostateAccounting? microstates, RuntimeWorkerCreationPolicy? creation)
        : this(
            ioWorkerCount,
            microstates,
            creation,
            DirtyNativePoolParameters.DefaultCpuWorkers
        )
    {
    }

    internal DirtyNativeOwner(
        int ioWorkerCount,
        RuntimeMicrostateAccounting? microstates,
        RuntimeWorkerCreationPolicy? creation,
        int cpuWorkerCount
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cpuWorkerCount, DirtyNativePoolParameters.MinimumCpuWorkers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cpuWorkerCount, DirtyNativePoolParameters.MaximumCpuWorkers);
        ArgumentOutOfRangeException.ThrowIfLessThan(ioWorkerCount, DirtyNativePoolParameters.MinimumIoWorkers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ioWorkerCount, DirtyNativePoolParameters.MaximumIoWorkers);
        Microstates = microstates;
        requestedCpuWorkers = cpuWorkerCount;
        cpuWorkers = new DirtyNativeWorker[cpuWorkerCount];
        ioWorkers522 = new DirtyNativeWorker[ioWorkerCount];
        workers522 = new DirtyNativeWorker[checked(ioWorkerCount + cpuWorkerCount)];
        var sharedCpu = new DirtyNativeQueue();
        for (int index = 0; index < cpuWorkers.Length; index++)
        {
            cpuWorkers[index] = new(
                this,
                DirtyNativeKind.Cpu,
                sharedCpu,
                creation,
                index + 1
            );
            workers522[index] = cpuWorkers[index];
        }
        cpu = cpuWorkers[0];
        var sharedIo = new DirtyNativeQueue();
        for (int index = 0; index < ioWorkers522.Length; index++)
        {
            ioWorkers522[index] = new(
                this,
                DirtyNativeKind.Io,
                sharedIo,
                creation,
                index + 1
            );
            workers522[index + cpuWorkers.Length] = ioWorkers522[index];
        }
        io = ioWorkers522[0];
        // Allocate join bookkeeping before the owner can start/publish work.
        retirementErrors522 = new List<Exception>(checked(workers522.Length * 2 + 1));
        quiescence522 = Task.WhenAll(workers522.Select(worker => worker.Quiesced.Task).ToArray());
        Completion = DirtyNativeOwnerFlow.Start(JoinAsync);
        if (Completion.IsFaulted)
            Completion.GetAwaiter().GetResult();
    }

    internal Task<Term> Enqueue(
        ProcessContext owner,
        DirtyNativeKind kind,
        string module,
        string function,
        IReadOnlyList<Term> arguments,
        Func<ProcessContext, IReadOnlyList<Term>, Term> body,
        Action<Task>? physicalSettlement521 = null
    )
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, DirtyNativeNames.Closed);
            owner.Cancellation.ThrowIfCancellationRequested();
            DirtyNativeWorker worker = kind switch
            {
                DirtyNativeKind.Cpu => cpu,
                DirtyNativeKind.Io => io,
                _ => throw new ArgumentException(DirtyNativeNames.BadKind)
            };
            StartLocked();
            invocations.EnsureCapacity(checked(invocations.Count + 1));
            var call = new DirtyNativeInvocation(
                owner,
                kind,
                module,
                function,
                arguments,
                body
            );
            LinkedListNode<DirtyNativeInvocation>? node = null;
            try
            {
                // Record physical custody before any worker can see the call.
                physicalSettlement521?.Invoke(call.Settled.Task);
                node = new(call);
                invocations.Add(call);
                worker.Queue.AddLast(node);
                worker.SignalLocked();
            }
            catch (Exception error)
            {
                if (node?.List is not null) worker.Queue.Remove(node);
                invocations.Remove(call);
                call.FailBeforeExecution(error);
                call.MarkSettled();
                throw;
            }

            return call.Outcome.Task;
        }
    }

    internal Task BeginClose()
    {
        lock (gate)
        {
            if (!closed)
            {
                ResumeScheduling();
                closed = true;
                foreach (DirtyNativeWorker worker in workers522)
                    worker.CloseLocked();
            }

            return Completion;
        }
    }

    internal Task DrainProcess(ProcessContext context)
    {
        lock (gate) return Task.WhenAll(invocations.Where(call => ReferenceEquals(call.Owner, context)).Select(call => call.Settled.Task));
    }

    internal bool TryTake(DirtyNativeWorker worker, out DirtyNativeInvocation? call, out bool closing)
    {
        lock (gate)
        {
            if (worker.Kind == DirtyNativeKind.Cpu)
                WaitForCpuWorkLocked(worker);
            closing = closed;
            if (schedulingPaused && !closed)
            {
                call = null;

                return true;
            }
            call = worker.Queue.First?.Value;
            if (call is not null) worker.Queue.RemoveFirst();
            if (call is not null) call.Running = true;

            return call is not null || !closed;
        }
    }

    internal bool ClosedAndEmpty(DirtyNativeWorker worker)
    {
        lock (gate) return closed && worker.Queue.Count == 0;
    }

    internal void Completed(DirtyNativeInvocation call)
    {
        lock (gate) invocations.Remove(call);
        call.MarkSettled();
    }

    internal void FailWorker(Exception failure)
    {
        List<DirtyNativeInvocation> abandoned = new();
        lock (gate)
        {
            closed = true;
            while (cpu.Queue.First is { } c)
            {
                abandoned.Add(c.Value);
                cpu.Queue.RemoveFirst();
            }
            while (io.Queue.First is { } i)
            {
                abandoned.Add(i.Value);
                io.Queue.RemoveFirst();
            }
            foreach (DirtyNativeWorker worker in workers522)
                worker.CloseLocked();
        }
        foreach (var call in abandoned)
        {
            call.FailBeforeExecution(failure);
            Completed(call);
        }
    }

    internal bool HasDirtyWork428(ProcessContext context)
    {
        lock (gate) return invocations.Any(call => ReferenceEquals(call.Owner, context));
    }

    internal bool IsExecuting423(ProcessContext context)
    {
        lock (gate) return invocations.Any(call => ReferenceEquals(call.Owner, context) && call.PhysicallyExecuting423);
    }

    internal DirtyNativeSnapshot Snapshot()
    {
        lock (gate) return new(
            closed,
            invocations.Count(call => !call.Running),
            invocations.Count(call => call.Running),
            cpu.Alive,
            ioWorkers522.Any(worker => worker.Alive),
            cpu.ThreadId,
            io.ThreadId,
            Completion.IsCompletedSuccessfully
        );
    }

    private async Task JoinAsync()
    {
        List<Exception> failures = retirementErrors522;
        try
        {
            await quiescence522.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        foreach (DirtyNativeWorker worker in workers522)
        {
            try
            {
                worker.Join();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
        }
        foreach (DirtyNativeWorker worker in workers522)
        {
            try
            {
                worker.DisposeSignal();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
        }
        if (failures.Count != 0)
            throw new AggregateException(failures);
    }
}
