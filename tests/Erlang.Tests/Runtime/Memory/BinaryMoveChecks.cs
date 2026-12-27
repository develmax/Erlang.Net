using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.ResourceBinaryTestNames;
using static Erlang.Tests.BinaryMoveNames;

namespace Erlang.Tests;

internal static partial class BinaryMoveChecks
{
    internal static async Task Chain()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            object heap = Property(context, Heap);
            using var roots = (IDisposable)Call(heap, Enter)!;
            byte[] bytes = Enumerable.Range(0, 4096).Select(index => (byte)index).ToArray();
            var first = Root(roots, new BitString(bytes));
            var recipe = first.Value.SliceBits(8, 800);
            int recipeSlot = (int)Call(roots, Reserve)!;
            Call(
                roots,
                SetLocal,
                recipeSlot,
                recipe
            );
            var slice = Root(roots, recipe);
            var dead = Root(roots, new BitString(new byte[1024]));
            var second = Root(roots, new BitString(new byte[2048]));
            var one = Read(heap, first.Value);
            var two = Read(heap, second.Value);
            Check(Read(heap, slice.Value) == one && one.Address != two.Address);
            Check(two.Next == Read(heap, dead.Value).Address);
            Call(roots, Clear, dead.Slot);
            await Sweep(context);
            var after = Read(heap, first.Value);
            var top = Read(heap, second.Value);
            Check(one.Address != after.Address && two.Address != top.Address);
            Check(one.Data == after.Data && two.Data == top.Data);
            Check(top.Next == after.Address && after.Next == 0);
            Check(Read(heap, slice.Value) == after);
            await Count(context, 2);
            await Sweep(context, true);
            var promoted = Read(heap, first.Value);
            Check(promoted.Address != after.Address && promoted.Data == one.Data);
            Check(Read(heap, second.Value).Next == promoted.Address);
            Check(Read(heap, slice.Value) == promoted);
            Check(first.Value.ToArray().SequenceEqual(bytes));
            Check(slice.Value.ToArray().SequenceEqual(bytes.AsSpan(1, 100).ToArray()));
            Call(roots, Clear, recipeSlot);
            Call(roots, Clear, first.Slot);
            Call(roots, Clear, second.Slot);
            await Sweep(context);
            await Count(context, 1);
            Check(Read(heap, slice.Value).Data == one.Data && Read(heap, slice.Value).Next == 0);
            Check(slice.Value.ToArray().SequenceEqual(bytes.AsSpan(1, 100).ToArray()));
            Call(roots, Clear, slice.Slot);
            await Sweep(context);
            await Count(context, 0);
            ExpectRetired(slice.Value);

            return true;
        });
    }

    internal static async Task Pin()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            object heap = Property(context, Heap);
            using var roots = (IDisposable)Call(heap, Enter)!;
            var value = Root(roots, new BitString(new byte[2048]));
            var original = Read(heap, value.Value);
            using ((IDisposable)Call(
                heap,
                Borrow,
                roots,
                value.Value
            )!)
            {
                await Sweep(context);
                Check(original == Read(heap, value.Value));
            }
            await Sweep(context);
            var unpinned = Read(heap, value.Value);
            Check(unpinned.Data == original.Data && unpinned.Address != original.Address);
            object capability;
            lock (Property(heap, Gate))
            {
                object node = Lookup(heap, value.Value);
                capability = Call(
                    heap,
                    NativeRawAddressTestNames.Capture,
                    Property(node, NodeBlock),
                    0,
                    BinRefWords
                )!;
            }
            await Sweep(context);
            await Sweep(context, true);
            lock (Property(heap, Gate))
            {
                Check((nint)Property(capability, NativeRawAddressTestNames.Address) == unpinned.Address);
                Check(Read(heap, value.Value) == unpinned);
            }
            Call(roots, Clear, value.Slot);
            await Sweep(context);
            ExpectRetired(value.Value);
            lock (Property(heap, Gate))
            {
                try
                {
                    _ = Property(capability, NativeRawAddressTestNames.Address);
                    throw new InvalidOperationException(BinaryMoveNames.Failure);
                }
                catch (System.Reflection.TargetInvocationException error) when (error.InnerException is ObjectDisposedException) { }
            }

            return true;
        });
    }

    internal static Task Native() => NativeMagicReferenceFixture.Run(async fixture =>
    {
        object payload = fixture.CreatePayload();
        object domain = Property(fixture.Runtime, Domain);
        nint pointer = (nint)Property(payload, Pointer);
        byte[] data = Enumerable.Range(0, NativeResourceLifetimeNames.PayloadBytes).Select(index => (byte)index).ToArray();
        Marshal.Copy(
            data,
            0,
            pointer,
            data.Length
        );
        var view = (BitString)Call(
            domain,
            ResourceBinaryTestNames.Binary,
            payload,
            pointer + 1,
            (nuint)Bytes
        )!;
        await using var actor = new RuntimeNodeFoundationHostActor(fixture.Runtime);
        await actor.InvokeAsync(async context =>
        {
            object heap = Property(context, Heap);
            using var roots = (IDisposable)Call(heap, Enter)!;
            var regular = Root(roots, new BitString(new byte[4096]));
            var resource = Root(roots, view);
            var ordinary = Read(heap, regular.Value);
            var native = Read(heap, resource.Value);
            Check(native.Next == ordinary.Address);
            fixture.ReleaseNative();
            Check(!HibernateSweep(heap));
            Check(!((Task)Property(payload, Retired)).IsCompleted);
            Check(native == Read(heap, resource.Value) && ordinary == Read(heap, regular.Value));
            await Sweep(context);
            await Sweep(context, true);
            Check(!((Task)Property(payload, Retired)).IsCompleted);
            Check(native == Read(heap, resource.Value) && ordinary == Read(heap, regular.Value));
            Check((nint)Property(payload, Pointer) == pointer);
            Check(resource.Value.ToArray().SequenceEqual(data.Skip(1)));
            await Count(context, 2);
            Call(roots, Clear, resource.Slot);
            await Sweep(context);
            await ((Task)Property(payload, Retired)).WaitAsync(Deadline);
            await Count(context, 1);
            ExpectRetired(resource.Value);
            await Sweep(context);
            var moved = Read(heap, regular.Value);
            Check(moved.Data == ordinary.Data && moved.Address != ordinary.Address);

            return true;
        });
    });

    internal static async Task PortableReturn()
    {
        byte[] data = Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray();
        BitString escaped;
        await using (var vm = new ProcessRuntime(2))
        await using (var actor = new RuntimeNodeFoundationHostActor(vm))
        {
            vm.Send(actor.Process.Pid, new BitString(data));
            escaped = await actor.InvokeAsync(async context =>
            {
                BitString value = await Receive(context);
                await Count(context, 1);
                var slice = value.SliceBits(9, 1029);
                context.Dictionary[Term.I(1)] = Term.Tuple(value, slice);
                await Count(context, 1);
                await Sweep(context);
                var first = (TupleTerm)context.Dictionary[Term.I(1)];
                Check(first.Items[0].Equals(value) && first.Items[1].Equals(slice));
                context.Dictionary[Term.I(2)] = first.Items[1];
                await Count(context, 1);
                context.Dictionary[Term.I(3)] = new BitString(data);
                await Count(context, 2);
                context.Dictionary.Clear();
                await Sweep(context);
                await Count(context, 0);
                context.Dictionary[Term.I(1)] = value;
                await Count(context, 1);
                await Sweep(context);
                Check(context.Dictionary[Term.I(1)].Equals(value));

                return value;
            });
        }
        Check(escaped.ToArray().SequenceEqual(data));
    }

    internal static async Task OtherActor()
    {
        await using var vm = new ProcessRuntime(2);
        await using var second = new RuntimeNodeFoundationHostActor(vm);
        await using (var first = new RuntimeNodeFoundationHostActor(vm))
        {
            vm.Send(first.Process.Pid, new BitString(new byte[4096]));
            BitString detached = await first.InvokeAsync(async context =>
            {
                var value = await Receive(context);
                context.Dictionary[value] = Term.I(1);
                await Count(context, 1);

                return value;
            });
            await second.InvokeAsync(async context =>
            {
                context.Dictionary[Term.I(1)] = detached;
                await Count(context, 1);
                await Sweep(context);

                return true;
            });
        }
        await second.InvokeAsync(async context =>
        {
            await Sweep(context);
            await Count(context, 1);
            Check(context.Dictionary[Term.I(1)].Equals(new BitString(new byte[4096])));
            context.Dictionary.Clear();
            await Sweep(context);
            await Count(context, 0);

            return true;
        });
    }

    private static async Task<BitString> Receive(ProcessContext context)
        => await context.ReceiveAsync<BitString>(term => term as BitString, Deadline)
            ?? throw new TimeoutException(BinaryMoveNames.Failure);

    private static (BitString Value, int Slot) Root(IDisposable roots, BitString value)
    {
        int slot = (int)Call(roots, Reserve)!;

        return ((BitString)Call(
            roots,
            Adopt,
            slot,
            value
        )!, slot);
    }

    private static object Lookup(object heap, BitString value)
    {
        lock (Property(heap, Gate))
        {
            object?[] args = [value, null];
            Check((bool)Call(heap, Node, args)!);

            return args[1]!;
        }
    }

    private static (nint Address, nint Data, nint Next) Read(object heap, BitString value)
    {
        lock (Property(heap, Gate))
        {
            object node = Lookup(heap, value);
            nint address = (nint)Property(node, NodeAddress);

            return (address, (nint)Property(node, NativeBinary), Marshal.ReadIntPtr(address, NextOffset * IntPtr.Size));
        }
    }

    private static async Task Sweep(ProcessContext context, bool minor = false)
    {
        var modules = context.Runtime.Modules;
        if (minor)
            await modules.Call(
                context,
                Module,
                Gc,
                context.Self,
                Term.List(Term.Tuple(Term.A(BinaryMoveNames.Type), Term.A(Minor)))
            );
        else
            await modules.Call(context, Module, Gc);
    }

    private static async Task Count(ProcessContext context, int expected)
    {
        var info = (TupleTerm)await context.Runtime.Modules.Call(
            context,
            Module,
            Info,
            context.Self,
            Term.A(Binaries)
        );
        Check(Cons.Items(info.Items[1]).Count() == expected);
    }

    private static void ExpectRetired(BitString value)
    {
        try
        {
            _ = value.BitLength;
            throw new InvalidOperationException(BinaryMoveNames.Failure);
        }
        catch (ObjectDisposedException) { }
    }

    private static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException(BinaryMoveNames.Failure);
    }
}
