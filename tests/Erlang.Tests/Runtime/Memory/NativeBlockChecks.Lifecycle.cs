using System.Runtime.InteropServices;
using static Erlang.Term;
using static Erlang.Tests.AllocatorGatherHostAccess;
using Names = Erlang.Tests.NativeBlockTestNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    internal static async Task Persistent()
    {
        var runtime = await Create();
        await using (runtime)
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            const string literal = AllocatorGatherHostNames.Literal;
            const string table = AllocatorGatherHostNames.LongLived;
            await Configure(
                actor,
                runtime,
                literal,
                Names.Threshold
            );
            await Configure(
                actor,
                runtime,
                table,
                Names.Threshold
            );
            object persistent = Get(runtime, Names.PersistentTerms);
            object arena = Get(persistent, Names.Arena);

            Task<Term> Insert(int key) => actor.InvokeAsync(async context =>
                await (ValueTask<Term>)Call(
                    persistent,
                    Names.Put,
                    context,
                    I(key),
                    Tuple(I(key), I(Names.Marker)),
                    false
                )!);

            Task<Term> Read(int key) => actor.InvokeAsync(context =>
                Task.FromResult((Term)Call(
                    persistent,
                    Names.Get,
                    context,
                    I(key)
                )!));
            const int first = Names.InitialKey, second = first + 1;
            await Insert(first);
            using ((IDisposable)Call(arena, Names.AcquireSnapshot)!)
            {
                await Insert(second);
                await ObserveShared(
                    actor,
                    runtime,
                    literal,
                    2
                );
                await ObserveShared(
                    actor,
                    runtime,
                    table,
                    2
                );
                await actor.InvokeAsync(async context => await (ValueTask<Term>)Call(
                    persistent,
                    Names.Erase,
                    context,
                    I(first)
                )!);
                Require((await Read(second)).Equals(Tuple(I(second), I(Names.Marker))));
                Require(Live(runtime, Names.LiteralBlocks) > 0 && Live(runtime, Names.LongLivedBlocks) > 0);
            }
            Require((await Read(second)).Equals(Tuple(I(second), I(Names.Marker))));
        }

        Require(Live(runtime, Names.LiteralBlocks) == 0 && Live(runtime, Names.LongLivedBlocks) == 0);
    }

    internal static async Task Concurrent()
    {
        await using var runtime = await Create();
        await using var other = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await Configure(
            actor,
            runtime,
            AllocatorGatherHostNames.Standard,
            Names.Threshold
        );
        object foreign = Get(other, Names.AtomicsOwner);
        object separate = Allocate(foreign, false);
        try
        {
            Require(CarrierOf(separate) is null);
            object atomics = Get(runtime, Names.AtomicsOwner);
            object counters = Get(runtime, Names.CountersOwner);
            await Task.WhenAll(Enumerable.Range(0, Names.Workers).Select(worker => Task.Run(() =>
            {
                for (int trial = 0; trial < Names.Iterations; trial++)
                {
                    bool striped = (trial + worker) % 2 == 0;
                    object owner = striped ? counters : atomics;
                    object array = Allocate(owner, striped);
                    try
                    {
                        Require(CarrierOf(array) is not null);
                        nint pointer = (nint)Get(array, Names.Memory);
                        int offset = Extent(array) - sizeof(long);
                        Require(Marshal.ReadInt64(pointer, offset) == 0);
                        int marker = Names.Marker + worker;
                        Marshal.WriteInt64(pointer, offset, marker);
                        Thread.Yield();
                        Require(Marshal.ReadInt64(pointer, offset) == marker);
                    }
                    finally
                    {
                        Call(owner, Names.Retire, array);
                    }
                }
            })));
            Require(Live(runtime, Names.StandardBlocks) == 0);
        }
        finally
        {
            Call(foreign, Names.Retire, separate);
        }
    }
}
