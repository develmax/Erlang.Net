namespace Erlang;

public sealed class ProcessRuntimeOptions
{
    /// <summary>Reject BEAM loading, execution and runtime-launched child processes in this VM.</summary>
    public bool ManagedOnly { get; init; }

    public SchedulerStrategy Scheduler { get; init; } = SchedulerStrategy.CompatibleScheduler;

    /// <summary>Zero preserves FIFO. Other seeds vary the initial order of ordinary siblings.</summary>
    public uint SchedulerSeed { get; init; }

    public RuntimeTimeWarpMode TimeWarpMode { get; init; } = RuntimeTimeWarpMode.MultiTimeWarp;

    internal bool OwnedTermsPilot506 { get; init; }

    public RuntimeNativeMetadataImage? NativeMetadataImage { get; init; }

    /// <summary>Physical dirty CPU workers, initially online. Must fit the normal scheduler capacity.</summary>
    public int DirtyCpuSchedulerCount { get; init; } = DirtyNativePoolParameters.DefaultCpuWorkers;

    public int DirtyIoSchedulerCount { get; init; } = DirtyNativePoolParameters.DefaultIoWorkers;

    public int MaximumAtoms { get; init; } = AtomTableLimits.MaximumNames;

    public RuntimeWarningMapping WarningMapping { get; }

    public RuntimePrintableRange PrintableRange { get; }

    public ProcessRuntimeOptions(RuntimeWarningMapping warningMapping = RuntimeWarningMapping.Warning)
        : this(warningMapping, RuntimePrintableRange.Latin1)
    {
    }

    public ProcessRuntimeOptions(
        RuntimeWarningMapping warningMapping,
        RuntimePrintableRange printableRange
    )
    {
        if (warningMapping is not (RuntimeWarningMapping.Warning or RuntimeWarningMapping.Info or RuntimeWarningMapping.Error))
            throw new ArgumentOutOfRangeException(nameof(warningMapping));
        if (printableRange is not (RuntimePrintableRange.Latin1 or RuntimePrintableRange.Unicode))
            throw new ArgumentOutOfRangeException(nameof(printableRange));
        WarningMapping = warningMapping;
        PrintableRange = printableRange;
    }
}
