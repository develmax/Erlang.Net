namespace Erlang;

internal static class SequenceTraceRegistrations
{
    public static void Register(ModuleRegistry registry)
    {
        registry.RegisterCanonicalRuntimeRead535(
            ErlangModuleNames.Module,
            SequenceTraceNames.Set,
            2,
            (context, arguments) => ValueTask.FromResult(context.Runtime.SequenceTracing.Set(context, arguments[0], arguments[1]))
        );
        registry.RegisterCanonicalRuntimeRead535(
            ErlangModuleNames.Module,
            SequenceTraceNames.Info,
            1,
            (context, arguments) => ValueTask.FromResult(context.Runtime.SequenceTracing.Info(context, arguments[0]))
        );
        registry.RegisterCanonicalRuntimeRead535(
            ErlangModuleNames.Module,
            SequenceTraceNames.Print,
            1,
            (context, arguments) => ValueTask.FromResult(context.Runtime.SequenceTracing.Print(context, null, arguments[0]))
        );
        registry.RegisterCanonicalRuntimeRead535(
            ErlangModuleNames.Module,
            SequenceTraceNames.Print,
            2,
            (context, arguments) => ValueTask.FromResult(context.Runtime.SequenceTracing.Print(context, arguments[0], arguments[1]))
        );
        registry.Register(
            ErlangModuleNames.Module,
            SequenceTraceNames.SystemFlag,
            2,
            (context, arguments) => RuntimeSystemFlag.TrySet(arguments[0], out Term flagResult)
            ? ValueTask.FromResult(flagResult)
            : arguments[0] is Atom { Name: RuntimeSystemFlagNames.Allocator }
            ? ValueTask.FromResult(AllocatorControl.Set(context.Runtime, arguments[1]))
            : arguments[0] is Atom { Name: RuntimeSystemFlagNames.TraceControlWord }
            ? ValueTask.FromResult(context.Runtime.ExchangeTraceControlWord(arguments[1]))
            : arguments[0] is Atom { Name: RuntimeSystemFlagNames.ResetSequentialTrace }
            ? ValueTask.FromResult(context.Runtime.SequenceTracing.Reset())
            : arguments[0] is Atom { Name: RuntimeSystemFlagNames.SchedulingStatistics }
            ? ValueTask.FromResult(context.Runtime.Statistics.ChangeSchedulingStatistics(arguments[1]))
            : arguments[0] is Atom { Name: ErlangClockNames.TimeOffset }
                && arguments[1] is Atom { Name: RuntimeSystemFlagNames.FinalizeTimeOffset }
            ? ValueTask.FromResult(context.Runtime.FinalizeTimeOffset(context))
            : arguments[0] is Atom { Name: RuntimeMultiSchedulingNames.Flag }
            ? context.Runtime.ChangeMultiScheduling(context, arguments[1])
            : arguments[0] is Atom { Name: SequenceTraceNames.SystemTracer }
            ? ValueTask.FromResult(context.Runtime.SequenceTracing.SetTracer(arguments[1]))
            : arguments[0] is Atom { Name: RuntimeSystemLoggerNames.Flag }
            ? ValueTask.FromResult(context.Runtime.ExchangeSystemLogger(context, arguments[1]))
            : arguments[0] is Atom { Name: ResourcePolicyNames.MinimumHeap or ResourcePolicyNames.MinimumBinaryHeap } heapFlag
            ? ValueTask.FromResult(context.Runtime.ChangeHeapDefault(heapFlag, arguments[1]))
            : arguments[0] is Atom { Name: ProcessFullSweepNames.Flag }
            ? ValueTask.FromResult(ProcessFullSweepAfter.SetDefault(context, arguments))
            : arguments[0] is Atom { Name: ProcessSpawnResourceNames.MaximumHeap }
            ? ValueTask.FromResult(context.Runtime.ExchangeMaximumHeap(arguments[1]))
            : arguments[0] is Atom { Name: BacktraceDepthNames.Flag }
            ? ValueTask.FromResult(BacktraceDepthFlag.Set(context, arguments))
            : arguments[0] is Atom { Name: RuntimeStatisticsNames.MicrostateAccounting }
            ? context.Runtime.SetMicrostates(context, arguments[1])
            : arguments[0] is Atom { Name: RuntimeStatisticsNames.SchedulerWallTime }
            ? context.Runtime.SetPublicSchedulerWallTime(context, arguments[1])
            : arguments[0] is Atom { Name: ProcessSchedulerNames.Online }
            ? context.Runtime.ChangeSchedulersOnline(context, arguments[1])
            : arguments[0] is Atom { Name: DirtyNativeSchedulerNames.CpuOnline }
            ? ValueTask.FromResult(context.Runtime.ChangeDirtyCpuOnline(context, arguments[1]))
            : arguments[0] is Atom { Name: CodePurgerNames.Outstanding }
            ? ValueTask.FromResult(context.Runtime.ExchangeSystemRequestWindow432(context, arguments[1]))
            : CpuTopologyStateRegistrations.TrySystemFlag(
                context,
                arguments[0],
                arguments[1],
                out Term result
            )
            ? ValueTask.FromResult(result)
            : throw RuntimeSystemFlag.Invalid(context, arguments)
        );
        registry.Register(
            ErlangModuleNames.Module,
            SequenceTraceNames.SystemInfo,
            1,
            (context, arguments) => arguments[0] is Atom { Name: RuntimeSystemFlagNames.TraceControlWord }
            ? ValueTask.FromResult(context.Runtime.ReadTraceControlWord())
            : arguments[0] is Atom { Name: RuntimeSystemFlagNames.SchedulingStatistics or RuntimeSchedulingStatisticsNames.Total } scheduling
            ? ValueTask.FromResult(context.Runtime.Statistics.ReadSchedulingStatistics(scheduling.Name == RuntimeSchedulingStatisticsNames.Total))
            : arguments[0] is Atom { Name: ErlangClockNames.TimeOffset }
            ? ValueTask.FromResult<Term>(Term.A(context.Runtime.Clock.Status))
            : arguments[0] is Atom { Name: ErlangClockNames.TimeWarpMode }
            ? ValueTask.FromResult<Term>(Term.A(context.Runtime.Clock.Mode))
            : arguments[0] is Atom { Name: SequenceTraceNames.SystemTracer }
            ? ValueTask.FromResult<Term>(Term.Tuple(Term.A(SequenceTraceNames.SystemTracer), context.Runtime.SequenceTracing.Tracer()))
            : context.Runtime.TryMultiSchedulingInfo(arguments[0], out Term multiSchedulingInfo)
            ? ValueTask.FromResult(multiSchedulingInfo)
            : arguments[0] is Atom { Name: RuntimeSystemLoggerNames.Flag }
            ? ValueTask.FromResult(context.Runtime.ReadSystemLogger())
            : arguments[0] is Atom { Name: ProcessMessageQueueDataNames.Flag }
            ? ValueTask.FromResult<Term>(ProcessMessageQueueData.Atom(ProcessMessageQueueData.Default))
            : arguments[0] is Atom { Name: ResourcePolicyNames.MinimumHeap or ResourcePolicyNames.MinimumBinaryHeap } heapFlag
            ? ValueTask.FromResult(context.Runtime.HeapDefault(heapFlag))
            : arguments[0] is Atom { Name: ProcessFullSweepNames.Flag }
            ? ValueTask.FromResult<Term>(Term.Tuple(Term.A(ProcessFullSweepNames.Flag), Term.I(context.Runtime.DefaultFullSweepAfter)))
            : arguments[0] is Atom { Name: ProcessSpawnResourceNames.MaximumHeap }
            ? ValueTask.FromResult(context.Runtime.ReadMaximumHeap())
            : arguments[0] is Atom { Name: AtomRegistryInfoNames.AtomCount }
            ? ValueTask.FromResult<Term>(Term.I(context.Runtime.AtomCount))
            : arguments[0] is Atom { Name: AtomRegistryInfoNames.AtomLimit }
            ? ValueTask.FromResult<Term>(Term.I(context.Runtime.AtomLimit))
            : arguments[0] is Atom { Name: RuntimeDriverSystemInfoNames.ThreadPoolSize }
            ? ValueTask.FromResult(context.Runtime.ReadDriverThreadPoolSize1195(context))
            : arguments[0] is Atom { Name: RuntimeLocalNodeAdmissionNames.Creation } ? ValueTask.FromResult<Term>(Term.I(context.Runtime.LocalIdentity.Snapshot.Creation))
            : arguments[0] is Atom { Name: CodePurgerNames.Outstanding }
            ? ValueTask.FromResult(context.Runtime.ReadSystemRequestWindow432(context))
            : context.Runtime.TryReadVmBuildMetadata(arguments[0], out Term buildInfo)
            ? ValueTask.FromResult(buildInfo)
            : RuntimeBootstrapSystemInfo.TryRead(arguments[0], out Term bootstrapInfo)
            ? ValueTask.FromResult(bootstrapInfo)
            : context.Runtime.TrySchedulerInfo(context, arguments[0], out Term schedulerInfo)
            ? ValueTask.FromResult(schedulerInfo)
            : arguments[0] is Atom { Name: RuntimeActorDispatchNames.Schedulers }
            ? ValueTask.FromResult<Term>(Term.I(context.Runtime.ActorDispatchCapacity))
            : CpuTopologyStateRegistrations.TrySystemInfo(context, arguments[0], out Term result)
            ? ValueTask.FromResult(result)
            : throw new ErlangException(ErlangErrorReasons.BadArgument)
        );
    }
}
