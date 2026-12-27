// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// Adapted from OTP-29.2.1 erts/emulator/beam/erl_process.c, erts_set_schedulers_online.
namespace Erlang;

internal sealed partial class DirtyNativeOwner
{
    private readonly DirtyNativeWorker[] cpuWorkers;
    private int requestedCpuWorkers;

    internal int CpuWorkerCount => cpuWorkers.Length;

    internal int CpuWorkersOnline
    {
        get
        {
            lock (gate) return cpuWorkers.Count(worker => worker.CpuOnline);
        }
    }

    internal int ChangeCpuOnline(int count, int normalOnline)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, DirtyNativeNames.Closed);
            if (count < DirtyNativePoolParameters.MinimumCpuWorkers || count > CpuWorkerCount || count > normalOnline)
                throw new ErlangException(ErlangErrorReasons.BadArgument);

            return RequestCpuOnlineLocked(count);
        }
    }

    internal void ScaleCpuOnline(int normalCapacity, int previous, int requested)
    {
        lock (gate)
        {
            // OTP truncates at both percentage boundaries, even on a same-count normal request.
            const int percent = DirtyNativePoolParameters.Percent;
            int totalPercent = CpuWorkerCount * percent / normalCapacity;
            long onlinePercent = (long)requested * totalPercent / previous;
            int count = (int)(requestedCpuWorkers * onlinePercent / percent);
            RequestCpuOnlineLocked(Math.Max(DirtyNativePoolParameters.MinimumCpuWorkers, count));
        }
    }

    private int RequestCpuOnlineLocked(int count)
    {
        int previous = requestedCpuWorkers;
        if (previous != count)
        {
            requestedCpuWorkers = count;
            WakeCpuWorkersLocked();
        }

        return previous;
    }

    internal void WakeCpuWorkersLocked() => Monitor.PulseAll(gate);

    private void WaitForCpuWorkLocked(DirtyNativeWorker worker)
    {
        // A flag change returns the previous request immediately. A busy worker
        // acknowledges suspension only after the current invocation finishes.
        while (!closed)
        {
            worker.CpuOnline = worker.Identity <= requestedCpuWorkers;
            if (worker.CpuOnline && !schedulingPaused && worker.Queue.Count != 0)
                return;
            Monitor.Wait(gate);
        }
    }
}
