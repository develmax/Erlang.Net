namespace Erlang;

internal static class ProcessInfoAtoms
{
    public static readonly Atom Links = Term.A(ProcessInfoNames.Links);
    public static readonly Atom TrapExit = Term.A(ProcessInfoNames.TrapExit);
    public static readonly Atom GroupLeader = Term.A(ProcessInfoNames.GroupLeader);
    public static readonly Atom RegisteredName = Term.A(ProcessInfoNames.RegisteredName);
    public static readonly Atom Undefined = Term.A(ProcessRegistryAtoms.Undefined);

    public static bool IsSupported(Atom key) => key.Name is ProcessBinaryInfoNames.Binary or ProcessInfoLogicalNames.InitialCall or ProcessInfoLogicalNames.ErrorHandler or
        ProcessInfoLogicalNames.Priority or ProcessInfoLogicalNames.Reductions or ProcessInfoLogicalNames.Suspending or ProcessInfoNames.Links or ProcessInfoNames.TrapExit or ProcessInfoNames.GroupLeader or
        ProcessInfoNames.RegisteredName or ProcessInfoNames.Parent or ProcessInfoNames.CatchLevel or ProcessInfoNames.Label or ProcessInfoNames.LastCalls or ProcessInfoNames.Dictionary or ProcessInfoNames.Messages or
        ProcessInfoNames.MessageQueueLength or ProcessInfoNames.Monitors or ProcessInfoNames.MonitoredBy or ProcessInfoNames.Status or
        ProcessSpawnResourceNames.MinimumHeap or ProcessSpawnResourceNames.MinimumBinaryHeap or ProcessSpawnResourceNames.MaximumHeap or
        ProcessInfoResourceNames.Memory or ProcessInfoResourceNames.Trace or ProcessInfoResourceNames.SequentialTraceToken or
        ProcessInfoResourceNames.MagicReference or ProcessDisplayNames.Backtrace or
        ProcessInfoResourceNames.HeapSize or ProcessInfoResourceNames.StackSize or ProcessInfoResourceNames.TotalHeapSize or
        ProcessInfoResourceNames.GarbageCollectionInfo or ProcessInfoResourceNames.GarbageCollection or ProcessInfoNames.CurrentFunction or ProcessInfoNames.CurrentLocation or ProcessInfoNames.CurrentStackTrace or ProcessInfoNames.PriorityMessages or ProcessAsyncDistributionNames.Flag or ProcessFullSweepNames.Flag or ProcessMessageQueueDataNames.Flag;
}
