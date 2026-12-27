namespace Erlang;

internal sealed partial class RuntimeActorDispatcher
{
    private int[] cpuTargets = [];

    internal Term ReadSchedulerBindings()
    {
        int[] observed;
        lock (gate)
            observed = lanes.Select(lane => lane.BoundCpu).ToArray();

        return Term.Tuple(observed.Select(cpu => cpu < 0 ? (Term)Term.A(SchedulerCpuBindingNames.Unbound) : Term.I(cpu)).ToArray());
    }

    internal void SetSchedulerBindings(int[] processors)
    {
        lock (gate)
        {
            cpuTargets = processors;
            NotifySchedulerBindings();
        }
    }

    private int TargetCpu(RuntimeSchedulerLane lane)
    {
        int index = lane.Identity - ProcessSchedulerNames.First;

        return lane.Online && MultiSchedulingLaneMayRun(lane) && index < cpuTargets.Length ? cpuTargets[index] : -1;
    }

    private void NotifySchedulerBindings()
    {
        if (retiring || !normalWorkersStarted) return;
        foreach (var lane in lanes)
        {
            if (lane.Pumping || lane.BoundCpu == TargetCpu(lane)) continue;
            lane.Pumping = true;
            normalWorkers[lane.Identity - ProcessSchedulerNames.First].Signal();
        }
    }

    // Only the permanent normal scheduler thread calls this method. Changes
    // take effect at its next work boundary. Never pin the flag caller or a
    // pool thread. A sleeping or suspended worker also services the wakeup.
    private void ApplySchedulerBinding(RuntimeSchedulerLane lane)
    {
        int requested = TargetCpu(lane);
        if (requested == lane.BoundCpu || !OperatingSystem.IsWindows()) return;
        nuint mask = requested < 0 ? lane.SavedCpuMask : (nuint)1 << requested;
        nuint previous = WindowsSchedulerAffinity.SetCurrent(mask);
        if (previous == 0) return;
        if (lane.BoundCpu < 0) lane.SavedCpuMask = previous;
        if (requested < 0) lane.SavedCpuMask = 0;
        lane.BoundCpu = requested;
    }
}
