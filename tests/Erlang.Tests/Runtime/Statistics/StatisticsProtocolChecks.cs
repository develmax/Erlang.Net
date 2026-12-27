using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.StatisticsProtocolTestNames;
using Keys = Erlang.RuntimeStatisticsNames;
using Micro = Erlang.RuntimeMicrostateNames;
using Ram = Erlang.RamFileDriverProtocol;

namespace Erlang.Tests;

internal static class StatisticsProtocolChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Routes, AllSelectors);
        test(Invalid, Malformed);
        test(Signals, ResetSignals);
        test(Counts, CounterIsolation);
    }

    private static ProcessRuntime Create() => new(
        ProcessNodeDefaults.Local,
        null,
        ProcessTableParameters.DefaultCapacity,
        null,
        Normal,
        new ProcessRuntimeOptions
        {
            ManagedOnly = true,
            DirtyCpuSchedulerCount = DirtyCpu,
            DirtyIoSchedulerCount = DirtyIo
        }
    );

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static void Equal(Term actual, Term expected)
    {
        if (!actual.Equals(expected))
            throw new InvalidOperationException($"{Failure} {actual} != {expected}");
    }

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );

    private static ValueTask<Term> Read(ProcessContext context, string key)
        => Bif(context, Keys.Function, A(key));

    private static ValueTask<Term> Set(ProcessContext context, string key, Term value)
        => Bif(
            context,
            SequenceTraceNames.SystemFlag,
            A(key),
            value
        );

    private static BigInteger Number(Term value)
    {
        Require(value is Integer { Value.Sign: >= 0 });

        return ((Integer)value).Value;
    }

    private static BigInteger Vector(IEnumerable<Term> values, int length)
    {
        Term[] vector = values.ToArray();
        Require(vector.Length == length);

        return vector.Aggregate(BigInteger.Zero, (total, item) => total + Number(item));
    }

    private static void WallTime(Term result, int workers)
    {
        var seen = new HashSet<BigInteger>();
        foreach (TupleTerm row in Cons.Items(result))
        {
            Require(row.Items.Count == WorkerMapSize);
            Require(seen.Add(Number(row.Items[0])));
            Require(Number(row.Items[1]) <= Number(row.Items[2]));
        }
        Require(seen.SetEquals(Enumerable.Range(1, workers).Select(i => new BigInteger(i))));
    }

    private static BigInteger Workers(Term result)
    {
        var expected = new HashSet<Term>();
        foreach (var (kind, count) in new[] { (Micro.Scheduler, Normal), (Micro.DirtyCpu, DirtyCpu), (Micro.DirtyIo, DirtyIo) })
            foreach (int index in Enumerable.Range(1, count))
                expected.Add(Tuple(A(kind), I(index)));

        BigInteger total = 0;
        foreach (MapTerm worker in Cons.Items(result))
        {
            Require(worker.Entries.Count == WorkerMapSize);
            Require(expected.Remove(Tuple(worker.Get(A(Micro.Type)), worker.Get(A(Micro.Identity)))));
            var counters = (MapTerm)worker.Get(A(Micro.Counters));
            Require(counters.Entries.Count == Micro.States.Length);
            foreach (var key in Micro.States)
                total += Number(counters.Get(A(key)));
        }
        Require(expected.Count == 0);

        return total;
    }

    private static async Task AllSelectors()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var previous = new Dictionary<string, BigInteger>(StringComparer.Ordinal);

            async Task Snapshot(bool enabled)
            {
                var sampled = new HashSet<string>(StringComparer.Ordinal);

                ValueTask<Term> Sample(string key)
                {
                    Require(sampled.Add(key));

                    return Read(context, key);
                }

                // Worker counts can change independently of the two dirty queues.
                Require(Vector(Cons.Items(await Sample(Keys.ActiveTasks)), Normal + SingleQueue) > 0);
                Require(Vector(Cons.Items(await Sample(Keys.ActiveTasksAll)), Normal + BothQueues) > 0);
                Vector(Cons.Items(await Sample(Keys.RunQueueLengths)), Normal + SingleQueue);
                Vector(Cons.Items(await Sample(Keys.RunQueueLengthsAll)), Normal + BothQueues);
                Vector(((TupleTerm)await Sample(Keys.RunQueues)).Items, Normal + BothQueues);
                Number(await Sample(Keys.RunQueue));
                Number(await Sample(Keys.TotalRunQueueLengths));
                Number(await Sample(Keys.TotalRunQueueLengthsAll));
                Require(Number(await Sample(Keys.TotalActiveTasks)) > 0);
                Require(Number(await Sample(Keys.TotalActiveTasksAll)) > 0);
                foreach (string key in new[] { Keys.Reductions, Keys.ExactReductions, Keys.Runtime, Keys.WallClock })
                {
                    var sample = (TupleTerm)await Sample(key);
                    Require(sample.Items is [Integer, Integer]);
                    BigInteger current = Number(sample.Items[0]);
                    Require(current - previous.GetValueOrDefault(key) == Number(sample.Items[1]));
                    previous[key] = current;
                }
                Require(await Sample(Keys.ContextSwitches) is TupleTerm
                { Items: [Integer { Value.Sign: > 0 }, Integer { Value.IsZero: true }] });
                Require(await Sample(Keys.GarbageCollection) is TupleTerm
                { Items: [Integer { Value.Sign: >= 0 }, Integer { Value.Sign: >= 0 }, Integer { Value.IsZero: true }] });
                Equal(await Sample(Keys.Io), Bytes(0, 0));
                var wall = await Sample(Keys.SchedulerWallTime);
                var all = await Sample(Keys.SchedulerWallTimeAll);
                BigInteger states = Workers(await Sample(Keys.MicrostateAccounting));
                if (enabled)
                {
                    WallTime(wall, Normal + DirtyCpu);
                    WallTime(all, Normal + DirtyCpu + DirtyIo);
                    Require(states > 0);
                }
                else
                {
                    Equal(wall, A(ProcessRegistryAtoms.Undefined));
                    Equal(all, A(ProcessRegistryAtoms.Undefined));
                    Require(states.IsZero);
                }
                Require(sampled.Count == Samples);
            }

            await Snapshot(false);
            Equal(await Set(context, Keys.SchedulerWallTime, CoreModules.Boolean(true)), CoreModules.Boolean(false));
            Equal(await Set(context, Keys.MicrostateAccounting, CoreModules.Boolean(true)), CoreModules.Boolean(false));
            await Snapshot(true);
            Equal(await Set(context, ProcessSchedulerNames.Online, I(1)), I(Normal));
            await Snapshot(true);
            Equal(await Set(context, ProcessSchedulerNames.Online, I(Normal)), I(1));
            await Snapshot(true);
            Equal(await Set(context, Keys.SchedulerWallTime, CoreModules.Boolean(false)), CoreModules.Boolean(true));
            Equal(await Set(context, Keys.MicrostateAccounting, CoreModules.Boolean(false)), CoreModules.Boolean(true));
            Equal(await Set(context, Keys.MicrostateAccounting, A(Micro.Reset)), CoreModules.Boolean(false));
            await Snapshot(false);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Malformed()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            foreach (Term value in new Term[]
            {
                A(Unknown), CoreModules.Boolean(false), A(ProcessGarbageCollectionNames.Function), I(0), Nil.Value,
                List(A(Keys.Runtime)), Tuple(A(Keys.WallClock)), new BitString(Payload.ToArray()), new MapTerm([])
            })
            {
                try
                {
                    await Bif(context, Keys.Function, value);
                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    Require(error.ExceptionClass == ErlangExceptionClasses.Error);
                    Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
                    Equal(
                        error.StackTraceTerm,
                        List(Tuple(
                            A(ErlangModuleNames.Module),
                            A(Keys.Function),
                            List(value),
                            List(Tuple(A(ErlangErrorMetadataNames.ErrorInfo), ErlangErrorHelperMetadata.Info))
                        ))
                    );
                }
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task ResetSignals()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var sentinel = A(Marker);

            async Task CheckMailbox(bool present)
            {
                Term keys = List(A(ProcessInfoNames.Status), A(ProcessInfoNames.MessageQueueLength), A(ProcessInfoNames.Messages));
                Term result = await Bif(
                    context,
                    ProcessInfoNames.Function,
                    context.Self,
                    keys
                );
                Equal(
                    result,
                    List(
                        Tuple(A(ProcessInfoNames.Status), A(ProcessInfoStatusNames.Running)),
                        Tuple(A(ProcessInfoNames.MessageQueueLength), I(present ? 1 : 0)),
                        Tuple(A(ProcessInfoNames.Messages), present ? List(sentinel) : Nil.Value)
                    )
                );
            }

            foreach (bool enabled in new[] { false, true, false })
            {
                await Set(context, Keys.MicrostateAccounting, CoreModules.Boolean(enabled));
                for (int index = 0; index < Repetitions; index++)
                {
                    Equal(await Bif(
                        context,
                        SequenceTraceNames.Send,
                        context.Self,
                        sentinel
                    ), sentinel);
                    Equal(await Set(context, Keys.MicrostateAccounting, A(Micro.Reset)), CoreModules.Boolean(enabled));
                    await CheckMailbox(true);
                    var delivered = await context.ReceiveAsync<Term>(m => m.Equals(sentinel) ? m : null, RuntimeNodeFoundationHostActorParameters.Deadline);
                    Equal(delivered ?? Nil.Value, sentinel);
                    await CheckMailbox(false);
                    var counters = Workers(await Read(context, Keys.MicrostateAccounting));
                    if (!enabled) Require(counters.IsZero);
                    await CheckMailbox(false);
                }
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static Term Bytes(int input, int output)
        => Tuple(Tuple(A(PortNames.Input), I(input)), Tuple(A(PortNames.Output), I(output)));

    private static async Task CounterIsolation()
    {
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(ErlangModuleNames.Module)]),
            new RuntimeLibraryStartupOptions(bootstrapFileSystem: true) { ManagedOnly = true },
            CancellationToken.None
        );
        await using var second = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var witness = new RuntimeNodeFoundationHostActor(second);

        async Task<Term> Peer()
            => await witness.InvokeAsync(async context =>
            {
                Equal(await Read(context, Keys.Io), Bytes(0, 0));

                return await Read(context, Keys.GarbageCollection);
            });

        var initial = await Peer();
        await actor.InvokeAsync(async context =>
        {
            Equal(await Read(context, Keys.Io), Bytes(0, 0));
            Term port = await Bif(
                context,
                PortNames.Open,
                Tuple(A(PortNames.Spawn), A(Ram.Name)),
                List(A(PortNames.Binary))
            );
            int received = 0;
            int sent = 0;

            async Task Command(byte[] request, Term response, int bytes)
            {
                Equal(await Bif(
                    context,
                    PortNames.Command,
                    port,
                    new BitString(request)
                ), CoreModules.Boolean(true));
                var reply = await context.ReceiveAsync<Term>(m => m, RuntimeNodeFoundationHostActorParameters.Deadline);
                Equal(reply ?? Nil.Value, Tuple(port, Tuple(A(PortNames.Data), response)));
                received += bytes;
                sent += request.Length;
                Equal(await Bif(
                    context,
                    PortNames.Info,
                    port,
                    A(PortNames.Input)
                ), Tuple(A(PortNames.Input), I(received)));
                Equal(await Bif(
                    context,
                    PortNames.Info,
                    port,
                    A(PortNames.Output)
                ), Tuple(A(PortNames.Output), I(sent)));
                Equal(await Read(context, Keys.Io), Bytes(received, sent));
            }

            await Command(
                [Ram.Open, 0, 0, 0, Ram.ReadMode | Ram.WriteMode, .. Payload],
                List(
                    I(Ram.NumberResponse),
                    I(0),
                    I(0),
                    I(0),
                    I(0)
                ),
                Ram.ResponseHeaderBytes
            );
            await Command(
                [Ram.Read, 0, 0, 0, checked((byte)Payload.Length)],
                Cons.From([I(Ram.DataResponse), I(0), I(0), I(0), I(Payload.Length)], new BitString(Payload.ToArray())),
                Ram.ResponseHeaderBytes + Payload.Length
            );
            Equal(await Bif(context, PortNames.Close, port), CoreModules.Boolean(true));
            Equal(await Read(context, Keys.Io), Bytes(received, sent));
            var before = (TupleTerm)await Read(context, Keys.GarbageCollection);
            Equal(await Bif(context, ProcessGarbageCollectionNames.Function), CoreModules.Boolean(true));
            var after = (TupleTerm)await Read(context, Keys.GarbageCollection);
            Require(Number(after.Items[0]) > Number(before.Items[0]));
            Require(Number(after.Items[1]) >= Number(before.Items[1]));
            Equal(after.Items[2], I(0));

            return true;
        });
        Equal(await Peer(), initial);
        runtime.AssertManagedOnly();
        second.AssertManagedOnly();
    }
}
