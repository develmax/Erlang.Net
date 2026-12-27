// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2018-2026. All Rights Reserved.
// Modified: lib/runtime_tools/src/scheduler.erl from OTP-29.2.1 ported to C#.
using static Erlang.SchedulerFunctionNames;
using static Erlang.Term;
using Source = Erlang.SchedulerSource;
using Stats = Erlang.RuntimeStatisticsNames;

namespace Erlang;

public static partial class SchedulerModule
{
    private static ValueTask<Term> SetWallTime(ProcessContext context, bool enabled)
        => Bif(
            context,
            ErtsInternalProtocol.SystemFlag,
            A(Stats.SchedulerWallTime),
            CoreModules.Boolean(enabled)
        );

    private static async ValueTask<Term> Read(ProcessContext context, string key, bool enable)
    {
        while (true)
        {
            Term rows;
            using (Source.Scope(
                context,
                enable ? Sample : GetSample,
                1,
                enable ? Source.SampleStatistics : Source.ReadStatistics
            ))
                rows = await Bif(context, Stats.Function, A(key));
            if (rows is not Atom { Name: CommonAtomNames.Undefined })
                return await Create(context, key, rows);
            if (!enable)
                return rows;
            using (Source.Scope(
                context,
                Sample,
                1,
                Source.Enable
            ))
                await SetWallTime(context, true);
        }
    }

    private static async ValueTask<Term> Create(ProcessContext context, string key, Term rows)
    {
        Term sorted;
        using (Source.Scope(
            context,
            Source.CreateSample,
            2,
            Source.Sort
        ))
            sorted = await Lists(context, ListModuleNames.Sort, rows);
        using var frame = Source.Scope(
            context,
            Source.CreateSample,
            2,
            Source.Map
        );
        var tag = new FunctionTerm(1, static (execution, args) => Tag((ProcessContext)execution, args[0]));

        return Tuple(A(key), await Lists(
            context,
            ListModuleNames.Map,
            tag,
            sorted
        ));
    }

    private static async ValueTask<Term> Tag(ProcessContext context, Term row)
    {
        if (row is not TupleTerm { Items: [var id, var active, var total] })
            throw Source.Clause(
                context,
                Source.TagFunction,
                Source.Map,
                row
            );
        using var callback = Source.Scope(
            context,
            Source.TagFunction,
            1,
            Source.Map
        );
        Term normal;
        Term cpu;
        using (Source.Scope(
            context,
            Source.Tag,
            1,
            Source.NormalCount
        ))
            normal = await Info(context, ErtsInternalProtocol.Schedulers);
        using (Source.Scope(
            context,
            Source.Tag,
            1,
            Source.CpuCount
        ))
            cpu = await Bif(
                context,
                ErlangOperators.Plus,
                normal,
                await Info(context, DirtyNativeSchedulerNames.Cpu)
            );
        string kind = id.CompareTo(normal) <= 0 ? Normal : id.CompareTo(cpu) <= 0 ? Cpu : Io;

        return Tuple(
            A(kind),
            id,
            active,
            total
        );
    }

    private static async ValueTask<Term> Measure(ProcessContext context, Term argument)
    {
        Term first;
        Term second;
        if (argument is Integer seconds && seconds.Value.Sign > 0)
        {
            using (Source.Unary(context, Source.Start))
                await SetWallTime(context, true);
            using (Source.Unary(context, Source.First))
                first = await Read(context, Stats.SchedulerWallTime, true);
            using (Source.Unary(context, Source.Wait))
            {
                Term timeout = await Bif(
                    context,
                    ErlangOperators.Multiply,
                    seconds,
                    I(MillisecondsPerSecond)
                );
                try
                {
                    await context.ReceiveErlangAsync<Term>(static _ => null, timeout);
                }
                catch (ErlangException error)
                {
                    throw context.CaptureSourceFailure(error);
                }
            }
            using (Source.Unary(context, Source.Second))
                second = await Read(context, Stats.SchedulerWallTime, true);
            // Match the source's normal-return path. The VM retires the
            // process-owned wall-time subscription if this actor exits.
            using (Source.Unary(context, Source.Stop))
                await SetWallTime(context, false);
        }
        else if (argument is TupleTerm { Items: [Atom { Name: Stats.SchedulerWallTime or Stats.SchedulerWallTimeAll } key, _] })
        {
            first = argument;
            using (Source.Unary(context, Source.Current))
                second = await Read(context, key.Name, true);
        }
        else
            throw Source.Clause(
                context,
                Utilization,
                Source.UnaryClause,
                argument
            );

        return await Calculate(context, first, second);
    }
}
