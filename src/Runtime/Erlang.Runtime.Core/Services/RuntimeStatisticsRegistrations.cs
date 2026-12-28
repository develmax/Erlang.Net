namespace Erlang;

internal static class RuntimeStatisticsRegistrations
{
    public static void Register(ModuleRegistry registry)
    {
        registry.Register(
            ErlangModuleNames.Module,
            RuntimeStatisticsNames.Function,
            1,
            (context, arguments) =>
        {
            if (arguments[0] is not Atom key)
                throw InvalidArguments(context, arguments);
            if (key.Name == RuntimeStatisticsNames.Io)
                return context.Runtime.SampleIo(context);
            if (key.Name == RuntimeStatisticsNames.ContextSwitches)
                return ValueTask.FromResult(context.Runtime.Statistics.SampleContextSwitches());
            if (key.Name == RuntimeStatisticsNames.ExactReductions)
                return SampleExactReductions(context);
            if (key.Name == RuntimeStatisticsNames.Reductions)
                return ValueTask.FromResult(context.Runtime.Statistics.Sample(key.Name));
            if (key.Name == RuntimeStatisticsNames.GarbageCollection)
                return context.Runtime.SampleGarbageCollection(context);
            if (key.Name is RuntimeStatisticsNames.WallClock or RuntimeStatisticsNames.Runtime)
            {
                try
                {
                    return ValueTask.FromResult(context.Runtime.Statistics.Sample(key.Name));
                }
                catch (Exception exception) when (exception is NotSupportedException or System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    throw new ErlangException(RuntimeStatisticsNames.NotSupported);
                }
            }
            if (key.Name is RuntimeStatisticsNames.SchedulerWallTime or RuntimeStatisticsNames.SchedulerWallTimeAll)
                return context.Runtime.SampleSchedulerWallTime(context, key.Name == RuntimeStatisticsNames.SchedulerWallTimeAll);
            if (key.Name == RuntimeStatisticsNames.MicrostateAccounting)
                return context.Runtime.SampleMicrostates(context);
            if (RuntimeSchedulerStatistics.IsQueue(key.Name))
                return ValueTask.FromResult(context.Runtime.SampleSchedulerQueues(key.Name));
            if (RuntimeStatisticsNames.IsPhysical(key.Name))
                throw new ErlangException(RuntimeStatisticsNames.NotSupported);

            throw InvalidArguments(context, arguments);
        }
        );
    }

    private static async ValueTask<Term> SampleExactReductions(ProcessContext context)
    {
        // The requester's own turn may still be running. Other normal
        // workers must have published their charges before this read.
        using (await context.Runtime.AcquireExactReductionBarrier(context))
        {
            context.Cancellation.ThrowIfCancellationRequested();

            return context.Runtime.Statistics.Sample(RuntimeStatisticsNames.ExactReductions);
        }
    }

    private static ErlangException InvalidArguments(ProcessContext context, IReadOnlyList<Term> arguments) => new(ErlangErrorReasons.BadArgument)
    {
        ExplicitStackTrace = true,
        StackTraceTerm = context.CaptureErrorStack(
            Cons.From(arguments),
            new MapTerm([new KeyValuePair<Term, Term>(Term.A(RuntimeStatisticsNames.ErrorModule), Term.A(RuntimeStatisticsNames.ErrorFormatter))]),
            RuntimeStatisticsNames.Function
        )
    };
}
