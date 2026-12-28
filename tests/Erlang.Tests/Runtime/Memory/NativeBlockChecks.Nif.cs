using System.Runtime.InteropServices;
using static Erlang.Tests.AllocatorGatherHostAccess;
using Names = Erlang.Tests.NativeBlockTestNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    internal static async Task Nif()
    {
        const string name = AllocatorGatherHostNames.Driver;
        const int limit = AllocatorControlTestNames.SampleLength;
        const int offset = limit - sizeof(long) - 1;
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object domain = Get(runtime, Names.Domain);
        object owner = Activator.CreateInstance(typeof(ProcessRuntime).Assembly.GetType(AllocatorGatherHostNames.Nif)!, true)!;
        Call(owner, Names.Join, domain);

        nint New(int bytes) => (nint)Call(owner, Names.NewBlock, (nuint)bytes)!;

        nint Resize(nint pointer, int bytes) => (nint)Call(
            owner,
            Names.Resize,
            pointer,
            (nuint)bytes
        )!;

        void Ledger(ulong expected, ulong backing)
        {
            object state = Get(owner, Names.Snapshot);
            Require((ulong)Get(state, Names.Requested) == expected);
            Require((ulong)Get(state, Names.Backing) == backing);
        }

        try
        {
            Call(owner, Names.Window, AllocatorGatherHostNames.NifModule);
            nint original = New(limit);
            Marshal.WriteInt64(original, offset, Names.Marker);
            await Configure(
                actor,
                runtime,
                name,
                limit
            );
            nint zero = New(0);
            nint shared = Resize(original, limit - 1);
            Require(shared != original && Marshal.ReadInt64(shared, offset) == Names.Marker);
            Require(Live(owner, Names.Pool) == 1);
            Ledger(limit - 1, limit);
            await ObserveShared(
                actor,
                runtime,
                name,
                2,
                limit
            );

            nint standalone = Resize(shared, limit);
            Require(Marshal.ReadInt64(standalone, offset) == Names.Marker);
            Ledger(limit, limit + 1);
            Call(owner, Names.Free, zero);
            Require(Live(owner, Names.Pool) == 0);
            Require(Extents(await Query(
                actor,
                runtime,
                name,
                true
            )).SequenceEqual(new ulong[] { limit }));

            await Configure(
                actor,
                runtime,
                name,
                limit + 1
            );
            nint moved = Resize(standalone, limit);
            Require(moved != standalone && Marshal.ReadInt64(moved, offset) == Names.Marker);
            nint other = New(limit);
            Marshal.WriteInt64(other, offset, Names.Marker);
            nint empty = Resize(moved, 0);
            Require(empty != moved && empty != other);
            Require(Marshal.ReadInt64(other, offset) == Names.Marker);
            Ledger(limit, limit + 1);
            await ObserveShared(
                actor,
                runtime,
                name,
                2,
                limit + 1
            );
            Require(!(bool)Call(owner, Names.End)!);
        }
        finally
        {
            Call(owner, Names.Reclaim);
            Require((bool)Call(owner, Names.End)!);
        }
        Ledger(0, 0);
        Require(Live(owner, Names.Pool) == 0);
        Require(Extents(await Query(
            actor,
            runtime,
            name,
            true
        )).Length == 0);
    }
}
