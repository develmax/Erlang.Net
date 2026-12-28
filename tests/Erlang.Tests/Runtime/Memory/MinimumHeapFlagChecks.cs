using System.Numerics;
using System.Reflection;
using static Erlang.Term;
using static Erlang.Tests.MinimumHeapFlagNames;

namespace Erlang.Tests;

internal static class MinimumHeapFlagChecks
{
    internal static async Task Logical()
    {
        foreach (bool enabled in new[] { false, true })
        {
            await using var runtime = OwnedGuestRuntimeFactory.Create(enabled);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                foreach (var (key, initial, requested, rounded) in new[]
                {
                    (MinHeap, 233, 2000, 2586), (MinBinary, 46422, 200000, 318187)
                })
                {
                    Check((await Set(context, key, requested)).Equals(I(initial)));
                    foreach (Term invalid in new Term[] { I(-1), A(BadArgument), Nil.Value, new Integer(BigInteger.One << 59) })
                    {
                        try
                        {
                            await Call(
                                context,
                                ProcessFlag,
                                A(key),
                                invalid
                            );
                            throw new InvalidOperationException(Failure);
                        }
                        catch (ErlangException error) when (error.Reason.Equals(A(BadArgument))) { }
                    }
                    Check((await Set(context, key, 0)).Equals(I(rounded)));
                    Check((await Call(
                        context,
                        SystemFlag,
                        A(key),
                        I(requested)
                    )).Equals(I(initial)));
                    Check((await Set(context, key, 1)).Equals(I(initial)));
                    Check((await Call(
                        context,
                        SystemFlag,
                        A(key),
                        I(initial)
                    )).Equals(I(rounded)));
                    Check((await Set(context, key, 1)).Equals(I(rounded)));
                }

                return true;
            });
        }
    }

    internal static async Task Physical()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await Call(context, Gc);
            long initial = CapacityWords(context);
            Check((await Set(context, MinHeap, 2000)).Equals(I(233)));
            Check((await Set(context, MinBinary, 200000)).Equals(I(46422)));
            Check(CapacityWords(context) == initial && initial < 2586);
            await Call(context, Gc);
            Check(CapacityWords(context) == 2586);
            await VerifyBinary(
                context,
                46422,
                46422,
                0,
                0
            );
            Check((await Set(context, MinHeap, 0)).Equals(I(2586)));
            Check(CapacityWords(context) == 2586);
            await Call(context, Gc);
            Check(CapacityWords(context) == 233);
            var binary = new BitString(new byte[4096]);
            await Call(
                context,
                Put,
                A(Payload),
                binary
            );
            await Call(context, Gc);
            await VerifyBinary(
                context,
                318187,
                318187,
                512,
                0
            );
            Check((await Set(context, MinBinary, 0)).Equals(I(318187)));
            await Call(
                context,
                Gc,
                context.Self,
                List(Tuple(A(Kind), A(Minor)))
            );
            await VerifyBinary(
                context,
                159093,
                318187,
                0,
                512
            );
            Check((await Call(context, Get, A(Payload))).Equals(binary));
            await Call(context, Erase, A(Payload));
            await Call(context, Gc);
            await VerifyBinary(
                context,
                79546,
                159093,
                0,
                0
            );
            await Call(context, Gc);
            await VerifyBinary(
                context,
                79546,
                159093,
                0,
                0
            );

            return true;
        });
    }

    internal static async Task Limit()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        foreach (int limit in new[] { 3000, 8000 })
        {
            var child = runtime.Spawn(async context =>
            {
                var options = new MapTerm(new Dictionary<Term, Term>
                {
                    [A(Size)] = I(limit),
                    [A(Logger)] = A(Disabled)
                });
                await Call(
                    context,
                    ProcessFlag,
                    A(MaxHeap),
                    options
                );
                Check((await Set(context, MinHeap, 4000)).Equals(I(233)));
                await Call(context, Gc);
                Check(CapacityWords(context) == 4185);

                return Nil.Value;
            });
            var reason = await child.Completion.WaitAsync(MinimumHeapFlagNames.Timeout);
            Check(reason.Equals(A(limit == 3000 ? Killed : Normal)));
        }
    }

    internal static async Task Concurrent()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        Pid target = actor.Process.Pid;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = actor.InvokeAsync(async context =>
        {
            int count = 0;
            while (!finish.Task.IsCompleted)
            {
                await Set(context, MinHeap, (count & 1) == 0 ? 2000 : 0);
                await Set(context, MinBinary, (count++ & 1) == 0 ? 200000 : 0);
                ready.TrySetResult();
                await Task.Yield();
            }

            return count;
        });
        try
        {
            await ready.Task.WaitAsync(MinimumHeapFlagNames.Timeout);
            await observer.InvokeAsync(async context =>
            {
                var keys = List(
                    A(MinHeap),
                    A(MinBinary),
                    A(Policy),
                    A(MinHeap)
                );
                for (int i = 0; i < 128; i++)
                {
                    var snapshot = await Call(
                        context,
                        ProcessInfo,
                        target,
                        keys
                    );
                    var policy = Value(snapshot, Policy);
                    foreach (var pair in Cons.Items(snapshot).Cast<TupleTerm>())
                        if (pair.Items[0] is Atom { Name: MinHeap or MinBinary } key)
                            Check(pair.Items[1].Equals(Value(policy, key.Name)));
                }

                return true;
            });
        }
        finally
        {
            finish.TrySetResult();
            Check(await writer > 0);
        }
    }

    private static long CapacityWords(ProcessContext context)
    {
        const BindingFlags members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        object heap = typeof(ProcessContext).GetProperty(ResourcePolicyTestNames.Heap, members)!.GetValue(context)!;

        return (long)heap.GetType().GetProperty(Capacity, members)!.GetValue(heap)!;
    }

    private static async Task VerifyBinary(
        ProcessContext context,
        int youngLimit,
        int oldLimit,
        int young,
        int old
    )
    {
        var snapshot = (TupleTerm)await Call(
            context,
            ProcessInfo,
            context.Self,
            A(Details)
        );
        Term stats = snapshot.Items[1];
        Check(Value(stats, YoungBinary).Equals(I(youngLimit)) && Value(stats, OldBinary).Equals(I(oldLimit)));
        Check(Value(stats, YoungPressure).Equals(I(young)) && Value(stats, OldPressure).Equals(I(old)));
    }

    private static Term Value(Term list, string name)
        => Cons.Items(list).Cast<TupleTerm>().Single(pair => pair.Items[0].Equals(A(name))).Items[1];

    private static ValueTask<Term> Set(ProcessContext context, string name, int value)
        => Call(
            context,
            ProcessFlag,
            A(name),
            I(value)
        );

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            MinimumHeapFlagNames.Module,
            function,
            args
        );

    private static void Check(bool result)
    {
        if (!result) throw new InvalidOperationException(Failure);
    }
}
