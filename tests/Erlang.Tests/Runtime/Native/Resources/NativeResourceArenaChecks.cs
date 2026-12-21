using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;
using static Erlang.Tests.NativeResourceArenaNames;

namespace Erlang.Tests;

internal static class NativeResourceArenaChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint resource);

    internal static async Task ArenaSurvivesImageCloseAndSupportsForeignFree()
    {
        foreach (bool owned in new[] { false, true })
        {
            await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.Ready;
            object arena = Property(runtime, Arena);
            object first = NativeResourceArenaAccess.Owner(runtime);
            object second = NativeResourceArenaAccess.Owner(runtime);
            object remainder = NativeResourceArenaAccess.Owner(runtime);
            try
            {
                nint child = (nint)Call(first, "Allocate", (nuint)ChildBytes)!;
                Marshal.WriteByte(child, Marker);
                NativeResourceArenaAccess.Close(first);
                NativeResourceLifetimeAccess.Check((int)Property(first, "Count") == 1 && Marshal.ReadByte(child) == Marker);
                bool held = false;
                try
                {
                    Call(arena, "ReclaimFinal528");
                }
                catch (InvalidOperationException)
                {
                    held = true;
                }
                NativeResourceLifetimeAccess.Check(held && (int)Property(first, "Count") == 1);
                nint local = (nint)Call(second, "Allocate", (nuint)LocalBytes)!;
                using (NativeResourceArenaAccess.Scope(second))
                {
                    NativeResourceArenaAccess.Free(child);
                    NativeResourceArenaAccess.Free(local);
                }
                NativeResourceLifetimeAccess.Check((int)Property(first, "Count") == 0 && (int)Property(second, "Count") == 0);
                nint foreign = (nint)Call(second, "Allocate", (nuint)ForeignBytes)!;
                Exception? failure = null;
                var thread = new Thread(() =>
                {
                    try
                    {
                        NativeResourceArenaAccess.Free(foreign);
                    }
                    catch (Exception error)
                    {
                        failure = error;
                    }
                });
                thread.Start();
                NativeResourceLifetimeAccess.Check(thread.Join(Deadline));
                NativeResourceLifetimeAccess.Check(failure is null && (int)Property(second, "Count") == 0);
                NativeResourceArenaAccess.Close(second);
                nint leakedUntilVmExit = (nint)Call(remainder, "Allocate", (nuint)RemainderBytes)!;
                NativeResourceArenaAccess.Close(remainder);
                NativeResourceLifetimeAccess.Check((int)Property(remainder, "Count") == 1);
                await runtime.DisposeAsync();
                NativeResourceLifetimeAccess.Check((int)Property(remainder, "Count") == 0);
                bool gone = false;
                try
                {
                    NativeResourceArenaAccess.Static(PointerIndex, "Resolve528", leakedUntilVmExit);
                }
                catch (InvalidOperationException)
                {
                    gone = true;
                }
                NativeResourceLifetimeAccess.Check(gone);
                object snapshot = Property(arena, "Snapshot");
                NativeResourceLifetimeAccess.Check((int)Property(snapshot, "JoinedOwners") == 0
                    && (int)Property(Property(snapshot, "Allocations"), "Count") == 0);
            }
            finally
            {
                NativeResourceArenaAccess.Close(first);
                NativeResourceArenaAccess.Close(second);
                NativeResourceArenaAccess.Close(remainder);
            }
        }
    }

    internal static async Task NewDestructorFreesOldImageChildAllocation()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.Ready;
        var first = NativeResourceMagicAccess.Pending(runtime);
        var next = NativeResourceMagicAccess.Pending(runtime);
        object allocatorA = NativeResourceArenaAccess.ProviderOwner(runtime, first.Provider);
        object allocatorB = NativeResourceArenaAccess.ProviderOwner(runtime, next.Provider);
        int oldCalls = 0, newCalls = 0;
        byte observed = 0;
        Exception? callbackFailure = null;
        Destructor oldDestructor = (_, _) => Interlocked.Increment(ref oldCalls);
        Destructor newDestructor = (_, resource) =>
        {
            try
            {
                nint child = Marshal.ReadIntPtr(resource);
                observed = Marshal.ReadByte(child);
                NativeResourceArenaAccess.Free(child);
                Interlocked.Increment(ref newCalls);
            }
            catch (Exception error)
            {
                callbackFailure = error;
            }
        };
        IDisposable? root = null;
        try
        {
            object oldLoad = NativeResourceMagicAccess.Begin(runtime, first);
            using var oldTransaction = (IDisposable)oldLoad;
            var type = NativeResourceMagicAccess.Open(
                oldLoad,
                NativeResourceArenaNames.TypeName,
                1,
                Marshal.GetFunctionPointerForDelegate(oldDestructor)
            );
            NativeResourceMagicAccess.Publish(oldLoad, first);
            nint child = (nint)Call(allocatorA, "Allocate", (nuint)ChildBytes)!;
            Marshal.WriteByte(child, Marker);
            object payload = Call(
                Property(runtime, Domain),
                "Allocate524",
                type.Type!,
                (nuint)PayloadBytes
            )!;
            Marshal.WriteIntPtr((nint)Property(payload, "Pointer524"), child);
            root = (IDisposable)Call(payload, "RetainRoot524")!;
            Call(payload, "ReleaseNative524");
            object newLoad = NativeResourceMagicAccess.Begin(runtime, next);
            using var newTransaction = (IDisposable)newLoad;
            var replacement = NativeResourceMagicAccess.Open(
                newLoad,
                NativeResourceArenaNames.TypeName,
                2,
                Marshal.GetFunctionPointerForDelegate(newDestructor)
            );
            NativeResourceLifetimeAccess.Check(ReferenceEquals(type.Type, replacement.Type));
            NativeResourceMagicAccess.Publish(newLoad, next);
            await NativeResourceMagicAccess.Retire(runtime, first);
            NativeResourceArenaAccess.Close(allocatorA);
            NativeResourceLifetimeAccess.Check(first.Owner.Disposed && (int)Property(allocatorA, "Count") == 1 && Marshal.ReadByte(child) == Marker);
            root.Dispose();
            await ((Task)Property(payload, "Retired524")).WaitAsync(Deadline);
            NativeResourceLifetimeAccess.Check(callbackFailure is null && observed == Marker && oldCalls == 0 && newCalls == 1
                && (int)Property(allocatorA, "Count") == 0);
            await NativeResourceMagicAccess.Retire(runtime, next);
            NativeResourceArenaAccess.Close(allocatorB);
        }
        finally
        {
            root?.Dispose();
            NativeResourceArenaAccess.Close(allocatorA);
            NativeResourceArenaAccess.Close(allocatorB);
            GC.KeepAlive(oldDestructor);
            GC.KeepAlive(newDestructor);
        }
    }
}
