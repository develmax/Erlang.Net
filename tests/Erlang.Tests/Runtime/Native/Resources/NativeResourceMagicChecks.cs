using System.Reflection;
using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

internal static class NativeResourceMagicChecks
{
    private const string TypeName527 = "resource527_type";
    private const string RolledBack527 = "resource527_rolled_back";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task PhysicalMagicHeaderAndIdentity()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        var provider = Provider(runtime);
        object payload = Allocate(runtime, provider.Provider, 0);
        nint user = (nint)Property(payload, "Pointer524");
        Type layout = typeof(ProcessRuntime).Assembly.GetType("Erlang.NativeResourceMagic", true)!;
        int offset = (int)layout.GetProperty("UserOffset527", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        int binaryOffset = (int)layout.GetProperty("BinaryBytesOffset527", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        nint binary = user - offset;
        long allocated = (long)Property(payload, "AllocationBytes");
        NativeResourceLifetimeAccess.Check(Marshal.ReadInt64(binary, NativeResourceTestLayout.Flags) == 1);
        NativeResourceLifetimeAccess.Check(Marshal.ReadInt64(binary, NativeResourceTestLayout.ReferenceCount) == 1);
        NativeResourceLifetimeAccess.Check(Marshal.ReadInt64(binary, NativeResourceTestLayout.OriginalSize) == allocated - binaryOffset);
        var reference = (ReferenceTerm)Call(Property(runtime, "ReferenceResources"), "MakeNativeResource524", payload)!;
        NativeResourceLifetimeAccess.Check(unchecked((uint)Marshal.ReadInt32(binary, NativeResourceTestLayout.Reference0)) == reference.Words[0]);
        NativeResourceLifetimeAccess.Check(unchecked((uint)Marshal.ReadInt32(binary, NativeResourceTestLayout.Reference1)) == reference.Words[1]);
        NativeResourceLifetimeAccess.Check(unchecked((uint)Marshal.ReadInt32(binary, NativeResourceTestLayout.Reference2)) == reference.Words[2]);
        BitString view = Binary(runtime, payload);
        NativeResourceLifetimeAccess.Check((int)Property(view, "ReferencedByteSize") == allocated - binaryOffset);
        using var root = (IDisposable)Call(payload, "RetainRoot524")!;
        NativeResourceLifetimeAccess.Check(Marshal.ReadInt64(binary, NativeResourceTestLayout.ReferenceCount) == 2);
        Call(payload, "ReleaseNative524");
        NativeResourceLifetimeAccess.Check(Marshal.ReadInt64(binary, NativeResourceTestLayout.ReferenceCount) == 1);
        root.Dispose();
        await ((Task)Property(payload, "Retired524")).WaitAsync(Deadline);
        await ((Task)Call(provider.Bindings, "RetireAsync")!).WaitAsync(Deadline);
    }

    internal static async Task CreateDuplicateOrderAndRollback()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        var image = NativeResourceMagicAccess.Pending(runtime);
        object transaction = NativeResourceMagicAccess.Begin(runtime, image);
        using var transactionLease = (IDisposable)transaction;
        var first = NativeResourceMagicAccess.Open(transaction, TypeName527, 1);
        var second = NativeResourceMagicAccess.Open(transaction, TypeName527, 1);
        NativeResourceLifetimeAccess.Check(first.Type is not null && second.Type is not null && !ReferenceEquals(first.Type, second.Type));
        NativeResourceLifetimeAccess.Check(first.Tried == 1 && second.Tried == 1);
        NativeResourceMagicAccess.Publish(transaction, image);
        NativeResourceLifetimeAccess.Check(ReferenceEquals(first.Type, Call(
            NativeResourceMagicAccess.Table(runtime),
            "Find527",
            "resource527_protocol",
            TypeName527
        )));
        var rejected = NativeResourceMagicAccess.Open(transaction, TypeName527, 3);
        NativeResourceLifetimeAccess.Check(rejected.Type is null && rejected.Tried == 3);
        var image2 = NativeResourceMagicAccess.Pending(runtime);
        object rollback = NativeResourceMagicAccess.Begin(runtime, image2);
        using var rollbackLease = (IDisposable)rollback;
        var pending = NativeResourceMagicAccess.Open(rollback, RolledBack527, 1);
        NativeResourceLifetimeAccess.Check(pending.Type is not null);
        ((IDisposable)rollback).Dispose();
        NativeResourceLifetimeAccess.Check(Call(
            NativeResourceMagicAccess.Table(runtime),
            "Find527",
            "resource527_protocol",
            RolledBack527
        ) is null);
        ((IDisposable)image2.Reservation).Dispose();
        await ((Task)Call(image2.Bindings, "RetireAsync")!).WaitAsync(Deadline);
        await image2.Owner.DisposeAsync();
        await NativeResourceMagicAccess.Retire(runtime, image);
    }

    internal static async Task TakeoverUsesNewPhysicalDestructor()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        var first = NativeResourceMagicAccess.Pending(runtime);
        int oldCalls = 0, newCalls = 0;
        Destructor oldDestructor = (_, _) => Interlocked.Increment(ref oldCalls);
        Destructor newDestructor = (_, _) => Interlocked.Increment(ref newCalls);
        object oldLoad = NativeResourceMagicAccess.Begin(runtime, first);
        using var oldLoadLease = (IDisposable)oldLoad;
        var original = NativeResourceMagicAccess.Open(
            oldLoad,
            TypeName527,
            1,
            Marshal.GetFunctionPointerForDelegate(oldDestructor)
        );
        NativeResourceMagicAccess.Publish(oldLoad, first);
        object payload = Call(
            Property(runtime, Domain),
            "Allocate524",
            original.Type!,
            (nuint)PayloadBytes
        )!;
        using var root = (IDisposable)Call(payload, "RetainRoot524")!;
        Call(payload, "ReleaseNative524");
        var next = NativeResourceMagicAccess.Pending(runtime);
        object newLoad = NativeResourceMagicAccess.Begin(runtime, next);
        using var newLoadLease = (IDisposable)newLoad;
        var replacement = NativeResourceMagicAccess.Open(
            newLoad,
            TypeName527,
            2,
            Marshal.GetFunctionPointerForDelegate(newDestructor)
        );
        NativeResourceLifetimeAccess.Check(ReferenceEquals(original.Type, replacement.Type) && replacement.Tried == 2);
        NativeResourceMagicAccess.Publish(newLoad, next);
        await NativeResourceMagicAccess.Retire(runtime, first);
        NativeResourceLifetimeAccess.Check(oldCalls == 0 && newCalls == 0);
        root.Dispose();
        await ((Task)Property(payload, "Retired524")).WaitAsync(Deadline);
        NativeResourceLifetimeAccess.Check(oldCalls == 0 && newCalls == 1);
        await NativeResourceMagicAccess.Retire(runtime, next);
        GC.KeepAlive(oldDestructor);
        GC.KeepAlive(newDestructor);
    }
}
