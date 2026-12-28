using System.Diagnostics;
using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.SchedulerManagedTestNames;
using Api = Erlang.Tests.SchedulerManagedTestNames;
using Stats = Erlang.RuntimeStatisticsNames;

namespace Erlang.Tests;

internal static class SchedulerManagedChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Startup, Selection);
        test(Samples, Sampling);
        test(Seconds, Timed);
        test(Totals, Weighted);
        test(Numbers, Arithmetic);
        test(Errors, Failures);
    }

    private static Task<ProcessRuntime> Create() => ProcessRuntime.CreateWithOptionsAsync(
        new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Name, [ListModuleNames.Module]),
            RuntimeModuleSelection.Managed(ListModuleNames.Module)
        ]),
        new RuntimeLibraryStartupOptions { ManagedOnly = true, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 },
        CancellationToken.None
    );

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(Failure);
    }

    private static void Equal(Term value, Term expected)
    {
        if (!value.Equals(expected))
            throw new InvalidOperationException($"{Failure} {value} != {expected}");
    }

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] terms)
        => context.Runtime.Modules.Call(
            context,
            Name,
            function,
            terms
        );

    private static ValueTask<Term> Flag(ProcessContext context, bool enabled)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            ErtsInternalProtocol.SystemFlag,
            A(Stats.SchedulerWallTime),
            CoreModules.Boolean(enabled)
        );

    private static Term Wrap(params Term[] rows) => Tuple(A(Stats.SchedulerWallTime), List(rows));

    private static Term All(params Term[] rows) => Tuple(A(Stats.SchedulerWallTimeAll), List(rows));

    private static Term Row(
        string type,
        int id,
        long active,
        long total
    )
        => Tuple(
            A(type),
            I(id),
            I(active),
            I(total)
        );

    private static async Task Selection()
    {
        await using var defaults = new ProcessRuntime();
        Require(!defaults.Modules.IsModuleLoaded(Name));
        try
        {
            RuntimeModuleSelection.Managed(Name);
            throw new InvalidOperationException(Failure);
        }
        catch (ArgumentException) { }
        try
        {
            _ = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Name, [ListModuleNames.Module])]);
            throw new InvalidOperationException(Failure);
        }
        catch (ArgumentException) { }
        await using var runtime = await Create();
        var library = runtime.LibrarySelection.Modules.Single(module => module.Module == Name);
        Require(SchedulerModule.OtpApplication == Application && library.Backend == RuntimeModuleBackend.Managed);
        Require(library.InputSha256 is null && library.NativePrimitives.Count == 0);
        Require(library.Dependencies.Single() is { Module: ListModuleNames.Module, Backend: RuntimeModuleBackend.Managed });
        Require(library.ManagedAssemblies.Any(provider =>
            provider.AssemblyName == typeof(SchedulerModule).Assembly.FullName
            && provider.ModuleVersionId == typeof(SchedulerModule).Module.ModuleVersionId));
        Require(library.Exports.Select(item => (item.Name, item.Arity)).ToHashSet().SetEquals(Exports));
        foreach (var (function, arity) in Exports)
            Require(runtime.Modules.HasExport(Name, function, arity));
        runtime.AssertManagedOnly();
    }

    private static void Tags(Term sample, int normal, bool all)
    {
        var pair = (TupleTerm)sample;
        Equal(pair.Items[0], A(all ? Stats.SchedulerWallTimeAll : Stats.SchedulerWallTime));
        var rows = Cons.Items(pair.Items[1]).Cast<TupleTerm>().ToArray();
        Require(rows.Length == normal + (all ? 2 : 1));
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            Equal(row.Items[0], A(i < normal ? Api.Normal : i == normal ? Api.Cpu : Api.Io));
            Equal(row.Items[1], I(i + 1));
            Require(row.Items[2] is Integer active && row.Items[3] is Integer total
                && active.Value.Sign >= 0 && total.Value >= active.Value);
        }
    }

    private static async Task Sampling()
    {
        await using var runtime = await Create();
        await using var other = new RuntimeNodeFoundationHostActor(runtime);
        await using (var caller = new RuntimeNodeFoundationHostActor(runtime))
        {
            int normal = await caller.InvokeAsync(async context =>
            {
                Equal(await Call(context, Api.GetSample), A(ErtsInternalProtocol.Undefined));
                Equal(await Call(context, Api.GetSampleAll), A(ErtsInternalProtocol.Undefined));
                int count = (int)((Integer)await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    ErtsInternalProtocol.SystemInfo,
                    A(ErtsInternalProtocol.Schedulers)
                )).Value;
                var first = await Call(context, Api.SampleAll);
                Tags(first, count, true);
                Tags(await Call(context, Api.GetSample), count, false);
                Tags(await Call(context, Api.Sample), count, false);
                Require(Cons.Items(await Call(context, Api.Utilization, first)).Any(
                    row => row is TupleTerm { Items: [Atom { Name: Api.Io }, _, FloatTerm, _] }));

                return count;
            });
            Tags(await other.InvokeAsync(async context => await Call(context, Api.GetSampleAll)), normal, true);
            Tags(await other.InvokeAsync(async context => await Call(context, Api.Sample)), normal, false);
        }
        Equal(await other.InvokeAsync(async context => await Call(context, Api.GetSample)), A(ErtsInternalProtocol.Undefined));
        runtime.AssertManagedOnly();
    }

    private static async Task Timed()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Equal(await Flag(context, true), CoreModules.Boolean(false));
            runtime.Send(context.Self, A(Marker));
            var wait = Stopwatch.StartNew();
            Term result = await Call(context, Api.Utilization, I(1));
            Require(wait.ElapsedMilliseconds >= MinimumWaitMilliseconds);
            Require(result is Cons { Head: TupleTerm { Items: [Atom { Name: Api.Total }, FloatTerm, _] } });
            Equal((await context.ReceiveAsync<Term>(static message => message, TimeSpan.Zero))!, A(Marker));
            Equal(await Flag(context, false), CoreModules.Boolean(true));
            Equal(await Call(context, Api.GetSample), A(ErtsInternalProtocol.Undefined));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Weighted()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var n = Row(
                Api.Normal,
                1,
                0,
                0
            );
            var c = Row(
                Api.Cpu,
                2,
                0,
                0
            );
            var d = Row(
                Api.Io,
                3,
                0,
                0
            );
            var n1 = Row(
                Api.Normal,
                1,
                100,
                100
            );
            var c1 = Row(
                Api.Cpu,
                2,
                50,
                100
            );
            var d1 = Row(
                Api.Io,
                3,
                100,
                100
            );
            Term mixed = await Call(
                context,
                Api.Utilization,
                All(n, c, d),
                Wrap(n1, c1)
            );
            Equal(await Call(
                context,
                Api.Utilization,
                Wrap(n, c),
                All(n1, c1, d1)
            ), mixed);
            Equal(await Call(
                context,
                Api.Utilization,
                Wrap(n, c),
                Wrap(n1, c1)
            ), mixed);
            var all = await Call(
                context,
                Api.Utilization,
                All(n, c, d),
                All(n1, c1, d1)
            );
            Equal(all, Cons.From(Cons.Items(mixed), List(Tuple(
                A(Api.Io),
                I(3),
                new FloatTerm(1),
                String(Percent100)
            ))));
            var rows = Cons.Items(mixed).ToArray();
            Equal(rows[0], Tuple(A(Api.Total), new FloatTerm(0.75), String(Percent75)));
            Equal(rows[^2], Tuple(
                A(Api.Normal),
                I(1),
                new FloatTerm(1),
                String(Percent100)
            ));
            Equal(rows[^1], Tuple(
                A(Api.Cpu),
                I(2),
                new FloatTerm(0.5),
                String(Percent50)
            ));
            var capacity = ProcessorCapacity.Detect();
            if (capacity.Available == 0)
                Require(rows.Length == 3);
            else
            {
                int limit = capacity.Quota > 0 ? Math.Min(capacity.Available, capacity.Quota) : capacity.Available;
                Require(rows.Length == 4 && rows[1] is TupleTerm { Items: [Atom { Name: Api.Weighted }, FloatTerm weight, _] }
                    && weight.Value == 0.75 * (2.0 / limit));
            }
            Equal(await Call(context, Api.GetSample), A(ErtsInternalProtocol.Undefined));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Arithmetic()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var initial = Wrap(Row(
                Api.Normal,
                1,
                0,
                0
            ));

            async Task Check(
                Term numerator,
                Term denominator,
                double ratio,
                string percent
            )
            {
                Term result = await Call(
                    context,
                    Api.Utilization,
                    initial,
                    Wrap(Tuple(
                        A(Api.Normal),
                        I(1),
                        numerator,
                        denominator
                    ))
                );
                Equal(Cons.Items(result).Last(), Tuple(
                    A(Api.Normal),
                    I(1),
                    new FloatTerm(ratio),
                    String(percent)
                ));
            }

            await Check(
                I(1),
                I(0),
                0.0,
                Percent0
            );
            await Check(
                I(1),
                new FloatTerm(-0.0),
                0.0,
                Percent0
            );
            await Check(
                I(0),
                I(-1),
                -0.0,
                PercentNegative0
            );
            var big = BigInteger.One << LargePower;
            await Check(
                new Integer(big + 19),
                new Integer(big - 17),
                1.0,
                Percent100
            );
            var empty = await Call(
                context,
                Api.Utilization,
                Wrap(),
                Wrap()
            );
            Equal(await Call(
                context,
                Api.Utilization,
                initial,
                Wrap(Row(
                    Api.Cpu,
                    1,
                    1,
                    2
                ))
            ), empty);
            Equal(await Call(
                context,
                Api.Utilization,
                initial,
                Wrap(Tuple(
                    A(Api.Normal),
                    new FloatTerm(1),
                    I(1),
                    I(2)
                ))
            ), empty);
            Equal(await Call(
                context,
                Api.Utilization,
                Wrap(A(Invalid)),
                initial
            ), empty);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Failures()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task Check(
                Term reason,
                string function,
                int line,
                params Term[] arguments
            )
            {
                try
                {
                    await Call(context, Api.Utilization, arguments);
                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    Equal(error.Reason, reason);
                    var first = (TupleTerm)Cons.Items(error.StackTraceTerm).First();
                    Equal(first.Items[0], A(Name));
                    Equal(first.Items[1], A(function));
                    Equal(
                        first.Items[3],
                        List(
                            Tuple(A(ErlangSourceLocationNames.File), String(SchedulerManagedTestNames.File)),
                            Tuple(A(ErlangSourceLocationNames.Line), I(line))
                        )
                    );
                }
            }

            var n = Row(
                Api.Normal,
                1,
                0,
                0
            );
            await Check(
                A(ErlangErrorReasons.FunctionClause),
                Api.Utilization,
                234,
                I(0)
            );
            await Check(
                A(ErlangErrorReasons.FunctionClause),
                Api.Utilization,
                260,
                Wrap(),
                I(0)
            );
            await Check(
                Tuple(A(Api.BadGenerators), Tuple(List(n), Nil.Value)),
                Zip,
                262,
                Wrap(n, n),
                Wrap(n)
            );
            await Check(
                A(ErlangErrorReasons.BadArithmetic),
                Api.SafeDivide,
                309,
                Wrap(n),
                Wrap(Tuple(
                    A(Api.Normal),
                    I(1),
                    new Integer(BigInteger.One << NoFloat),
                    I(100)
                ))
            );
            await Check(
                A(ErlangErrorReasons.BadArithmetic),
                Api.Percent,
                323,
                Wrap(n),
                Wrap(Tuple(
                    A(Api.Normal),
                    I(1),
                    new FloatTerm(1.0e307),
                    I(1)
                ))
            );
            await Check(
                A(ErlangErrorReasons.TimeoutValue),
                Api.Utilization,
                237,
                I(BadTimeout)
            );
            Require(await Call(context, Api.GetSample) is TupleTerm);
            Equal(await Flag(context, false), CoreModules.Boolean(true));
            Equal(await Call(context, Api.GetSample), A(ErtsInternalProtocol.Undefined));

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
