// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2018-2026. All Rights Reserved.
// Modified: lib/runtime_tools/src/scheduler.erl from OTP-29.2.1 ported to C#.
using static Erlang.SchedulerFunctionNames;
using static Erlang.Term;
using Source = Erlang.SchedulerSource;
using Stats = Erlang.RuntimeStatisticsNames;

namespace Erlang;

/// <summary>Selected runtime_tools scheduler utilities for the current runtime.</summary>
public static partial class SchedulerModule
{
    public const string Name = SchedulerLibraryNames.Module;
    public const string OtpApplication = SchedulerLibraryNames.Application;

    public static IReadOnlyList<(string Name, int Arity)> Exports { get; } = Array.AsReadOnly(new (string, int)[]
    {
        (Sample, 0), (GetSample, 0), (SampleAll, 0), (GetSampleAll, 0),
        (Utilization, 1), (Utilization, 2)
    });

    public static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var export in Exports)
            {
                string function = export.Name;
                target.RegisterReviewedManagedLibrary789(
                    Name,
                    function,
                    export.Arity,
                    (context, arguments) => Invoke(context, function, arguments)
                );
            }
        }));

    private static async ValueTask<Term> Invoke(ProcessContext context, string function, IReadOnlyList<Term> arguments)
    {
        using var tail = context.EnterSourceTailCall(Name, function);

        return function switch
        {
            Sample => await Read(context, Stats.SchedulerWallTime, true),
            GetSample => await Read(context, Stats.SchedulerWallTime, false),
            SampleAll => await Read(context, Stats.SchedulerWallTimeAll, true),
            GetSampleAll => await Read(context, Stats.SchedulerWallTimeAll, false),
            Utilization when arguments.Count == 1 => await Measure(context, arguments[0]),
            Utilization => await Calculate(context, arguments[0], arguments[1]),
            _ => throw new ErlangException(ErlangErrorReasons.UndefinedFunction)
        };
    }

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );

    private static ValueTask<Term> Lists(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ListModuleNames.Module,
            function,
            arguments
        );

    private static ValueTask<Term> Info(ProcessContext context, string key)
        => Bif(context, ErtsInternalProtocol.SystemInfo, A(key));
}
