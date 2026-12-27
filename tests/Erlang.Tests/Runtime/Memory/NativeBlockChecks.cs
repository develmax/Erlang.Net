using System.Runtime.InteropServices;
using static Erlang.Term;
using static Erlang.Tests.AllocatorGatherHostAccess;
using Names = Erlang.Tests.NativeBlockTestNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    private static object? CarrierOf(object array) =>
        array.GetType().GetProperty(Names.Carrier, Flags)!.GetValue(array);

    private static int Extent(object array) => checked((int)(ulong)Get(array, Names.AllocatedBytes));

    private static int Live(ProcessRuntime runtime, string pool) => (int)Get(Get(runtime, pool), Names.Live);

    private static object Allocate(object owner, bool counters, ulong cells = Names.Cells)
    {
        using var invocation = (IDisposable)Call(owner, Names.Enter)!;

        return Call(
            owner,
            Names.Allocate,
            cells,
            counters ? (object)Names.CounterLanes : true
        )!;
    }

    private static async Task Configure(
        RuntimeNodeFoundationHostActor actor,
        ProcessRuntime runtime,
        string name,
        int limit
    )
    {
        Term result = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            SequenceTraceNames.SystemFlag,
            A(RuntimeSystemFlagNames.Allocator),
            Tuple(A(name), A(AllocatorBackendNames.SingleBlockThreshold), I(limit))
        ));
        Require(result.Equals(A(AllocatorControlTestNames.Accepted)));
    }

    private static async Task ObserveShared(
        RuntimeNodeFoundationHostActor actor,
        ProcessRuntime runtime,
        string name,
        int minimum,
        int expectedBytes = 0
    )
    {
        var message = (TupleTerm)await Query(
            actor,
            runtime,
            name,
            true
        );
        var rows = Cons.Items(message.Items[1]).Cast<TupleTerm>().ToArray();
        Require(rows.Length == 1);
        var counts = (TupleTerm)Cons.Items(rows[0].Items[4]).Single();
        int occupied = checked((int)((Integer)counts.Items[2]).Value);
        Require(counts.Items[0].Equals(A(name)) && (int)((Integer)counts.Items[1]).Value >= minimum);
        Require(occupied > 0 && occupied < ((Integer)rows[0].Items[2]).Value);
        if (expectedBytes != 0)
            Require(occupied == expectedBytes);
        var histogram = (TupleTerm)rows[0].Items[5];
        Require(histogram.Items.Cast<Integer>().Any(item => item.Value > 0));
    }

    internal static async Task RealArrays()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (bool counters in new[] { true, false })
        {
            const string name = AllocatorGatherHostNames.Standard;
            await Configure(
                actor,
                runtime,
                name,
                Names.Threshold
            );
            object owner = Get(runtime, counters ? Names.CountersOwner : Names.AtomicsOwner);
            var owned = new List<object>();

            object Add()
            {
                object result = Allocate(owner, counters);
                owned.Add(result);

                return result;
            }
            try
            {
                object first = Add(), second = Add();
                int size = Extent(first);
                Require(size > AllocatorControlTestNames.MinimumThreshold && size < Names.Threshold);
                Require(CarrierOf(first) is not null && ReferenceEquals(CarrierOf(first), CarrierOf(second)));
                Require(Live(runtime, Names.StandardBlocks) == 1);
                await ObserveShared(
                    actor,
                    runtime,
                    name,
                    2,
                    size + Extent(second)
                );
                nint address = (nint)Get(second, Names.Memory);
                int offset = Extent(second) - sizeof(long);
                Marshal.WriteInt64(address, offset, Names.Marker);
                nint original = (nint)Get(first, Names.Memory);
                Marshal.WriteInt64(original, offset, Names.Marker);
                Call(owner, Names.Retire, first);
                owned.Remove(first);
                await ObserveShared(
                    actor,
                    runtime,
                    name,
                    1,
                    Extent(second)
                );

                bool reused = false;
                int capacity = (int)Get(CarrierOf(second)!, Names.Capacity);
                for (int attempt = 0; attempt <= capacity / size; attempt++)
                {
                    object replacement = Add();
                    if ((nint)Get(replacement, Names.Memory) != original)
                        continue;
                    Require(Marshal.ReadInt64(original, offset) == 0);
                    reused = true;
                    break;
                }
                Require(reused);
                await Configure(
                    actor,
                    runtime,
                    name,
                    size
                );
                Require(CarrierOf(Add()) is null);
                await Configure(
                    actor,
                    runtime,
                    name,
                    size + 1
                );
                Require(CarrierOf(Add()) is not null);
                Require(Marshal.ReadInt64(address, offset) == Names.Marker);
            }
            finally
            {
                foreach (object item in owned)
                    Call(owner, Names.Retire, item);
            }
            Require(Live(runtime, Names.StandardBlocks) == 0);
        }
    }
}
