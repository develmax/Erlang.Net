namespace Erlang;

internal sealed class ProcessSpawnOptions
{
    internal ProcessHeapLimit? MaximumHeap { get; private set; }
    private ulong minimumHeap;
    private ulong minimumBinaryHeap;
    private bool prioritySpecified;

    // OTP 29.2.1 erl_process.h SPO_USE_ARGS. A minimum virtual heap
    // option is validated even when the child will use the VM defaults.
    // Explicit normal priority and scheduler zero both activate the mask.
    private bool UsesSpawnArguments => minimumHeap != 0 || prioritySpecified || FullSweepAfter.HasValue
        || MaximumHeap is not null || SchedulerOptions.Count != 0;

    internal ProcessResourcePolicy ResolveHeapPolicy(ProcessResourcePolicy defaults)
        => !UsesSpawnArguments ? defaults : defaults with
        {
            MinimumHeapWords = Math.Max(defaults.MinimumHeapWords, minimumHeap),
            MinimumBinaryHeapWords = Math.Max(defaults.MinimumBinaryHeapWords, minimumBinaryHeap)
        };

    private void ReadMinimum(TupleTerm tuple)
    {
        var classes = ProcessRuntime.HeapClasses;
        try
        {
            ulong rounded = classes.Next(classes.NonnegativeSmall(tuple.Items[1]));
            if (tuple.Items[0] is Atom { Name: ResourcePolicyNames.MinimumHeap })
                minimumHeap = rounded;
            else
                minimumBinaryHeap = rounded;
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        }
    }

    internal List<Term> SchedulerOptions { get; } = new();
    internal ushort? FullSweepAfter { get; private set; }
    internal ProcessMessageQueueDataMode MessageQueueData { get; private set; } = ProcessMessageQueueData.Default;

    internal int ResolveScheduler(int configured)
    {
        int result = ProcessSchedulerNames.Unbound;
        foreach (var option in SchedulerOptions)
        {
            if (option is not TupleTerm { Items: [Atom, var value] })
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            result = ProcessSchedulerValues.Parse(value, configured);
        }

        return result;
    }

    public ProcessSchedulingPriority Priority { get; private set; } = ProcessSchedulingPriority.Normal;

    public bool AsyncDistribution
    {
        get; private set;
    }
    public bool Link
    {
        get; private set;
    }
    public bool PriorityLink
    {
        get; private set;
    }
    public bool Monitor
    {
        get; private set;
    }
    public ProcessMonitorOptions MonitorOptions { get; private set; } = ProcessMonitorOptions.Default;

    internal static ProcessSpawnOptions ParseRemote(Term value)
    {
        Term[] allOptions = Cons.Items(value).ToArray();
        ProcessSpawnResourceValidation resources = ProcessSpawnResourceOptions.Analyze(
            allOptions,
            IntPtr.Size * ProcessSpawnResourceNames.BitsPerByte
        );
        if (resources.Invalid)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        var result = new ProcessSpawnOptions();
        foreach (Term option in allOptions)
        {
            if (ProcessSpawnResourceOptions.IsResourceOption(option))
            {
                var tuple = (TupleTerm)option;
                if (tuple.Items[0] is not Atom { Name: ProcessSpawnResourceNames.MaximumHeap })
                    result.ReadMinimum(tuple);
                else
                    result.MaximumHeap = ProcessHeapLimit.Parse(tuple.Items[1]);
                continue;
            }
            if (option is TupleTerm { Items: [Atom { Name: ProcessSchedulerNames.Binding }, ..] })
            {
                result.SchedulerOptions.Add(option);
                continue;
            }
            var current = Parse(Term.List(option));
            if (option is TupleTerm { Items: [Atom { Name: ProcessAsyncDistributionNames.Flag }, _] })
                result.AsyncDistribution = current.AsyncDistribution;
            if (option is TupleTerm { Items: [Atom { Name: ProcessPriorityNames.Flag }, _] })
            {
                result.prioritySpecified = true;
                result.Priority = current.Priority;
            }
            if (option is TupleTerm { Items: [Atom { Name: ProcessFullSweepNames.Flag }, _] })
                result.FullSweepAfter = current.FullSweepAfter;
            if (option is TupleTerm { Items: [Atom { Name: ProcessMessageQueueDataNames.Flag }, _] })
                result.MessageQueueData = current.MessageQueueData;
            result.Link |= current.Link;
            if (option is TupleTerm { Items: [Atom { Name: ProcessSpawnOptionNames.Link }, _] })
                result.PriorityLink |= current.PriorityLink;
            result.Monitor |= current.Monitor;
            if (option is TupleTerm { Items: [Atom { Name: ProcessSpawnOptionNames.Monitor }, _] })
                result.MonitorOptions = current.MonitorOptions;
        }


        return result;
    }

    public static ProcessSpawnOptions Parse(Term value, int configuredSchedulers = int.MaxValue)
    {
        Term[] allOptions = Cons.Items(value).ToArray();
        ProcessSpawnResourceValidation resources = ProcessSpawnResourceOptions.Analyze(
            allOptions,
            IntPtr.Size * ProcessSpawnResourceNames.BitsPerByte
        );
        if (resources.Invalid)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        var result = new ProcessSpawnOptions();
        foreach (Term option in allOptions)
        {
            if (ProcessSpawnResourceOptions.IsResourceOption(option))
            {
                var tuple = (TupleTerm)option;
                if (tuple.Items[0] is not Atom { Name: ProcessSpawnResourceNames.MaximumHeap })
                    result.ReadMinimum(tuple);
                else
                    result.MaximumHeap = ProcessHeapLimit.Parse(tuple.Items[1]);
                continue;
            }
            switch (option)
            {
                case TupleTerm { Items: [Atom { Name: ProcessAsyncDistributionNames.Flag }, Atom { Name: ErlangBooleanAtoms.True }] }:
                    result.AsyncDistribution = true;
                    break;
                case TupleTerm { Items: [Atom { Name: ProcessAsyncDistributionNames.Flag }, Atom { Name: ErlangBooleanAtoms.False }] }:
                    result.AsyncDistribution = false;
                    break;
                case TupleTerm { Items: [Atom { Name: ProcessMessageQueueDataNames.Flag }, var queueValue] }:
                    result.MessageQueueData = ProcessMessageQueueData.Parse(queueValue);
                    break;
                case TupleTerm { Items: [Atom { Name: ProcessFullSweepNames.Flag }, var sweepValue] }:
                    result.FullSweepAfter = ProcessFullSweepAfter.ParseProcess(sweepValue);
                    break;
                case TupleTerm { Items: [Atom { Name: ProcessSchedulerNames.Binding }, var schedulerValue] }:
                    _ = ProcessSchedulerValues.Parse(schedulerValue, configuredSchedulers);
                    result.SchedulerOptions.Add(option);
                    break;
                case TupleTerm { Items: [Atom { Name: ProcessPriorityNames.Flag }, var priorityValue] }:
                    result.Priority = ProcessPriorityValues.Parse(priorityValue);
                    result.prioritySpecified = true;
                    break;
                case Atom { Name: ProcessSpawnOptionNames.Link }:
                    result.Link = true;
                    break;
                case Atom { Name: ProcessSpawnOptionNames.Monitor }:
                    result.Monitor = true;
                    result.MonitorOptions = ProcessMonitorOptions.Default;
                    break;
                case TupleTerm { Items: [Atom { Name: ProcessSpawnOptionNames.Link }, var flags] }:
                    result.PriorityLink = false;
                    foreach (Term flag in Cons.Items(flags))
                        if (flag is Atom { Name: ProcessSpawnOptionNames.Priority })
                            result.PriorityLink = true;
                        else
                            throw new ErlangException(ErlangErrorReasons.BadArgument);
                    result.Link = true;
                    break;
                case TupleTerm { Items: [Atom { Name: ProcessSpawnOptionNames.Monitor }, var flags] }:
                    bool priority = false;
                    string? alias = null;
                    Term tag = ProcessMonitorOptions.Default.Tag;
                    foreach (Term flag in Cons.Items(flags))
                    {
                        if (flag is Atom { Name: ProcessMonitorOptionNames.Priority })
                            priority = true;
                        else if (flag is TupleTerm { Items: [Atom { Name: ProcessMonitorOptionNames.Tag }, var custom] })
                            tag = custom;
                        else if (flag is TupleTerm { Items: [Atom { Name: ProcessMonitorOptionNames.Alias }, Atom { Name: ProcessAliasNames.Explicit or ProcessMonitorOptionNames.Demonitor or ProcessMonitorOptionNames.ReplyDemonitor } mode] })
                            alias = mode.Name;
                        else
                            throw new ErlangException(ErlangErrorReasons.BadArgument);
                    }
                    result.Monitor = true;
                    result.MonitorOptions = new(priority, alias, tag);
                    break;
                default:
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
        }


        return result;
    }
}
