using System.Reflection;
using System.Runtime.InteropServices;
using static Erlang.Tests.AllocatorGatherHostAccess;
using HeapNames = Erlang.Tests.AllocatorFirstFitNames;
using Names = Erlang.Tests.NativeBlockTestNames;

namespace Erlang.Tests;

internal static partial class NativeBlockChecks
{
    internal static async Task Binary()
    {
        const string name = AllocatorBackendNames.Binary;
        const int limit = AllocatorControlTestNames.SampleLength;
        int header = IntPtr.Size * Names.BinaryPrefixWords;
        byte[] payload = Enumerable.Range(0, limit - header - IntPtr.Size).Select(i => unchecked((byte)i)).ToArray();
        var bits = new BitString(payload);
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await Configure(
            actor,
            runtime,
            name,
            limit
        );

        IDisposable Capture() => (IDisposable)Call(runtime, Names.CaptureBacking, Get(bits, Names.BackingSource))!;
        using (var first = Capture())
        using (var second = Capture())
        using (var lease = (IDisposable)Call(first, Names.Retain)!)
        {
            nint initial = (nint)Get(first, Names.Pointer);
            nint other = (nint)Get(second, Names.Pointer);
            Require(initial != other);
            first.Dispose();
            Require(!((Task)Get(first, Names.Retired)).IsCompleted);
            Require(Marshal.ReadByte(initial, header + payload.Length - 1) == payload[^1]);
            await ObserveShared(
                actor,
                runtime,
                name,
                2,
                2 * (header + payload.Length)
            );
            lease.Dispose();
            Require(((Task)Get(first, Names.Retired)).IsCompletedSuccessfully);
            Require(Marshal.ReadByte(other, header + payload.Length - 1) == payload[^1]);
        }
        Require(Live(runtime, Names.BinaryStorage) == 0);

        // Use the production construction, BinRef, writer and pin paths.
        // A discarded growth must leave the original writer in place.
        const BindingFlags factory = BindingFlags.Static | BindingFlags.NonPublic;
        object initialWriter = typeof(BitString).GetMethod(Names.Initialize, factory)!.Invoke(null, [limit - header])!;
        object appended = typeof(BitString).GetMethod(Names.Append, factory)!.Invoke(null, [initialWriter, bits])!;
        object heap = Activator.CreateInstance(
            typeof(ProcessRuntime).Assembly.GetType(HeapNames.HeapName, true)!,
            Flags,
            null,
            new object[] { runtime },
            null
        )!;
        try
        {
            using var frame = (IDisposable)Call(heap, HeapNames.Enter)!;
            int slot = (int)Call(frame, HeapNames.Reserve)!;
            Call(
                frame,
                Names.Prepared,
                slot,
                appended
            );
            var local = (BitString)Call(frame, Names.Read, slot)!;
            object owner = Get(Get(local, Names.BackingSource), Names.Native);
            Require((bool)Get(owner, Names.Writable));
            nint before = (nint)Get(owner, Names.Pointer);
            Require(Extents(await Query(
                actor,
                runtime,
                name,
                true
            )).SequenceEqual(new ulong[] { limit }));
            using ((IDisposable)Call(
                owner,
                Names.Prepare,
                limit * 2,
                (nuint)0,
                (nuint)payload.Length,
                null!
            )!)
            {
                Require(Extents(await Query(
                    actor,
                    runtime,
                    name,
                    true
                )).SequenceEqual(new ulong[] { limit, (ulong)(limit * 2 + header) }));
            }
            Require((nint)Get(owner, Names.Pointer) == before);
            Require((bool)Get(owner, Names.Writable));
            await Configure(
                actor,
                runtime,
                name,
                limit + 1
            );
            Call(owner, Names.Pin);
            Require(!(bool)Get(owner, Names.Writable));
            Require((nint)Get(owner, Names.Pointer) != before);
            Require(local.ToArray().SequenceEqual(payload));
            await ObserveShared(
                actor,
                runtime,
                name,
                1,
                header + payload.Length
            );
        }
        finally
        {
            await (Task)Call(heap, HeapNames.Retire)!;
        }
        Require(Live(runtime, Names.BinaryStorage) == 0);
        Require(Extents(await Query(
            actor,
            runtime,
            name,
            true
        )).Length == 0);
    }
}
