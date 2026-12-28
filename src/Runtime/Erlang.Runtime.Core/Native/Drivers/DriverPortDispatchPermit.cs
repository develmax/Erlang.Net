namespace Erlang;

internal sealed class DriverPortDispatchPermit : IDisposable
{
    [ThreadStatic]
    private static DriverPortDispatchPermit? current;
    private readonly DriverPortDispatchPermit? previous;
    private readonly int thread;
    private readonly int lane;
    private readonly ProcessRuntime runtime;
    private bool disposed;

    private DriverPortDispatchPermit(ProcessRuntime runtime, int lane)
    {
        this.runtime = runtime;
        this.lane = lane;
        previous = current;
        thread = Environment.CurrentManagedThreadId;
        current = this;
    }

    internal static DriverPortDispatchPermit Enter(ProcessRuntime runtime, int lane)
    {
        if (lane < 1 || RuntimeActorExecutionTurn.IsRuntime(runtime))
            throw new InvalidOperationException(DriverPortDispatchNames.ActorLeak);

        return new(runtime, lane);
    }

    internal static int SelectedLane(ProcessRuntime runtime)
    {
        Require(runtime);

        return current!.lane;
    }

    internal static int IoLane(ProcessRuntime runtime)
        => current is { disposed: false } active && ReferenceEquals(active.runtime, runtime)
            ? active.lane : ProcessSchedulerNames.Unbound;

    internal static void Require(ProcessRuntime runtime)
    {
        if (current is null || !ReferenceEquals(current.runtime, runtime) || current.disposed)
            throw new InvalidOperationException(DriverPortDispatchNames.NoOnlineLane);
    }

    public void Dispose()
    {
        if (disposed) return;
        if (Environment.CurrentManagedThreadId != thread || !ReferenceEquals(current, this))
            throw new InvalidOperationException(DriverPortDispatchNames.NoOnlineLane);
        current = previous;
        disposed = true;
    }
}
