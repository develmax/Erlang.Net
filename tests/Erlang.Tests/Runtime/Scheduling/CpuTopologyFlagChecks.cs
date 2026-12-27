using static Erlang.Term;
using static Erlang.Tests.CpuTopologyFlagTestNames;
using Api = Erlang.CpuTopologyStateNames;
using Names = Erlang.CpuTopologyNames;
using Notice = Erlang.DebugInternalNames;
using Binding = Erlang.SchedulerCpuBindingNames;

namespace Erlang.Tests;

internal static class CpuTopologyFlagChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Exchange, SharedState);
        test(Invalid, InvalidArguments);
        test(Warnings, WarningDelivery);
        test(Bindings, SchedulerBindings);
        ProcessorCapacityChecks.Register(test);
    }

    private static void Equal(Term actual, Term expected)
    {
        if (!actual.Equals(expected))
            throw new InvalidOperationException($"{Failure} {actual} != {expected}");
    }

    private static ProcessRuntime Create(RuntimeWarningMapping mapping = RuntimeWarningMapping.Warning)
        => new(new ProcessRuntimeOptions(mapping) { ManagedOnly = true });

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] values)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            values
        );

    private static ValueTask<Term> Change(ProcessContext context, string name, Term value)
        => Bif(
            context,
            Api.SystemFlag,
            A(name),
            value
        );

    private static ValueTask<Term> Read(ProcessContext context, string name, string selector)
        => Bif(context, Api.SystemInfo, Tuple(A(name), A(selector)));

    private static Term LogicalCpu(int id) => Tuple(A(Names.Logical), I(id));

    private static Term External(int id) => List(Tuple(A(Names.Processor), LogicalCpu(id)));

    private static Term Internal(int id) => List(Tuple(
        A(Names.Cpu),
        I(CpuTopologyParameters.UnspecifiedIdentifier),
        I(0),
        I(CpuTopologyParameters.UnspecifiedIdentifier),
        I(CpuTopologySettingParameters.DefaultCoreIdentifier),
        I(CpuTopologySettingParameters.DefaultThreadIdentifier),
        I(id)
    ));

    private static async Task SharedState()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term undefined = A(ProcessRegistryAtoms.Undefined);
            await Change(context, RuntimeSystemLoggerNames.Flag, undefined);
            Term initial = await Read(context, Api.Internal, Api.Used);
            Equal(await Change(context, Api.Internal, Internal(Logical)), initial);
            Equal(await Change(context, Api.External, LogicalCpu(0)), External(Logical));
            Equal(await Read(context, Api.Internal, Api.Defined), Internal(0));
            Equal(await Bif(context, Api.Set, External(Logical)), External(0));
            Equal(await Bif(context, Api.SystemInfo, A(Api.External)), External(Logical));
            Equal(await Change(context, Api.Internal, Internal(0)), Internal(Logical));
            Equal(await Change(context, Api.External, undefined), External(0));
            Equal(await Read(context, Api.Internal, Api.Defined), undefined);
            Equal(await Read(context, Api.Internal, Api.Used), initial);
            if (context.Mailbox.Count != 0)
                throw new InvalidOperationException(Failure);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task InvalidArguments()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await Change(context, RuntimeSystemLoggerNames.Flag, A(ProcessRegistryAtoms.Undefined));
            await Bif(context, Api.Set, External(Logical));
            int largest = CpuTopologySettingParameters.MaximumLogicalIdentifier;
            Equal(await Change(context, Api.External, LogicalCpu(largest)), External(Logical));
            Term duplicate = Tuple(A(Names.Processor), LogicalCpu(0));
            foreach (var value in new Term[]
            {
                Nil.Value, LogicalCpu(-1), LogicalCpu(largest + 1), List(duplicate, duplicate), new Cons(duplicate, I(0))
            })
            {
                foreach (bool direct in new[] { true, false })
                {
                    try
                    {
                        if (direct)
                            await Bif(context, Api.Set, value);
                        else
                            await Change(context, Api.External, value);
                        throw new InvalidOperationException(Failure);
                    }
                    catch (ErlangException error)
                    {
                        Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
                        var expected = Tuple(
                            A(ErlangModuleNames.Module),
                            A(Api.Set),
                            List(value),
                            Cons.From(Cons.Items(ErlangErrorHelperMetadata.BadArgumentWithInfo).Append(
                                Tuple(A(ErlangErrorMetadataNames.ErrorInfo), ErlangErrorHelperMetadata.Info)
                            ))
                        );
                        Equal(error.StackTraceTerm, List(expected));
                    }
                    Equal(await Read(context, Api.Internal, Api.Defined), Internal(largest));
                }
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task SchedulerBindings()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await Change(context, RuntimeSystemLoggerNames.Flag, A(ProcessRegistryAtoms.Undefined));
            Term unbound = A(Binding.Unbound);
            Term bindings = Tuple(Enumerable.Repeat(unbound, runtime.ActorDispatchCapacity).ToArray());
            const string selector = RuntimeSystemFlagNames.SchedulerBindType;

            async Task Check()
            {
                Equal(await Bif(context, Api.SystemInfo, A(selector)), unbound);
                Equal(await Bif(context, Api.SystemInfo, A(Binding.Bindings)), bindings);
            }

            await Check();
            Equal(await Change(context, selector, unbound), unbound);
            Term online = await Change(context, ProcessSchedulerNames.Online, I(1));
            await Check();
            Term previousOrder = unbound;
            Term expectedBindings = bindings;
            if (OperatingSystem.IsWindows())
            {
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                nuint allowed = (nuint)process.ProcessorAffinity;
                if (allowed == 0) throw new InvalidOperationException(Failure);
                int cpu = System.Numerics.BitOperations.TrailingZeroCount(allowed);
                Term initial = await Read(context, Api.Internal, Api.Used);
                Equal(await Change(context, Api.Internal, Internal(cpu)), initial);
                expectedBindings = Tuple(Enumerable.Range(0, runtime.ActorDispatchCapacity)
                    .Select(i => i == 0 ? I(cpu) : unbound).ToArray());
            }

            async Task WaitFor(Term expected)
            {
                using var timeout = new CancellationTokenSource(RuntimeNodeFoundationHostActorParameters.Deadline);
                while (!expected.Equals(await Bif(context, Api.SystemInfo, A(Binding.Bindings))))
                    await Task.Delay(1, timeout.Token);
            }

            foreach (string order in new[]
            {
                Binding.Default, Binding.Spread, Binding.ProcessorSpread, Binding.ThreadSpread,
                Binding.ThreadNoNodeProcessorSpread, Binding.NoNodeProcessorSpread, Binding.NoNodeThreadSpread, Binding.NoSpread
            })
            {
                if (OperatingSystem.IsWindows())
                {
                    Equal(await Change(context, selector, A(order)), previousOrder);
                    previousOrder = A(order == Binding.Default ? Binding.ThreadNoNodeProcessorSpread : order);
                    Equal(await Bif(context, Api.SystemInfo, A(selector)), previousOrder);
                    await WaitFor(expectedBindings);
                    continue;
                }

                try
                {
                    await Change(context, selector, A(order));
                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    Equal(error.Reason, A(Binding.NotSupported));
                }
                await Check();
            }
            Equal(await Change(context, selector, unbound), previousOrder);
            await WaitFor(bindings);
            Equal(await Change(context, ProcessSchedulerNames.Online, online), I(1));
            await Check();

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task WarningDelivery()
    {
        foreach (var (mapping, level, tag) in new[]
        {
            (RuntimeWarningMapping.Warning, Notice.Warning, Notice.WarningMessage),
            (RuntimeWarningMapping.Info, Notice.Info, Notice.InfoMessage),
            (RuntimeWarningMapping.Error, Notice.Error, Notice.Error)
        })
        {
            await using var runtime = Create(mapping);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await using var logger = new RuntimeNodeFoundationHostActor(runtime);
            var leader = await actor.InvokeAsync(async context =>
            {
                await Change(context, RuntimeSystemLoggerNames.Flag, logger.Process.Pid);
                await Change(context, Api.Internal, Internal(0));
                await Bif(context, Api.Set, LogicalCpu(Logical));
                await Change(context, Api.External, LogicalCpu(0));
                try
                {
                    await Change(context, Api.External, Nil.Value);
                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
                }
                await Change(context, RuntimeSystemFlagNames.SchedulerBindType, A(Binding.Unbound));
                try
                {
                    await Change(context, RuntimeSystemFlagNames.SchedulerBindType, Nil.Value);
                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
                }

                return runtime.GetGroupLeader(context);
            });
            await logger.InvokeAsync(async context =>
            {
                foreach (var text in new[]
                {
                    CpuTopologyMessages.Deprecated, CpuTopologyMessages.Deprecated,
                    CpuTopologyMessages.DeprecatedSchedulerBinding, CpuTopologyMessages.DeprecatedSchedulerBinding
                })
                {
                    Term notice = await context.ReceiveAsync<Term>(value => value, RuntimeNodeFoundationHostActorParameters.Deadline)
                        ?? throw new TimeoutException(Failure);
                    if (notice is not TupleTerm { Items: [_, _, _, _, MapTerm metadata] } ||
                        metadata.Get(A(Notice.Time)) is not Integer time || time.Value <= 0)
                        throw new InvalidOperationException(Failure);
                    var origin = new MapTerm([
                        new(A(Notice.Emulator), CoreModules.Boolean(true)),
                        new(A(Notice.Tag), A(tag))
                    ]);
                    var expected = new MapTerm([
                        new(A(Notice.ErrorLogger), origin),
                        new(A(Notice.Pid), actor.Process.Pid),
                        new(A(Notice.GroupLeader), leader),
                        new(A(Notice.Time), time)
                    ]);
                    Equal(
                        notice,
                        Tuple(
                            A(Notice.Log),
                            A(level),
                            Term.String(Notice.Format),
                            List(Term.String(text)),
                            expected
                        )
                    );
                }
                if (context.Mailbox.Count != 0)
                    throw new InvalidOperationException(Failure);

                return true;
            });
            runtime.AssertManagedOnly();
        }
    }
}
