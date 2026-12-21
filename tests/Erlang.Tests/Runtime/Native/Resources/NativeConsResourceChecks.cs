using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

internal static class NativeConsResourceChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    internal static async Task CopiedCellKeepsResourceUntilLastEnvironmentClear()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        var provider = Provider(runtime);
        int destroyed = 0;
        Destructor callback = (_, _) => Interlocked.Increment(ref destroyed);
        object payload = Allocate(runtime, provider.Provider, Marshal.GetFunctionPointerForDelegate(callback));
        IDisposable? first = null, second = null, table = null;
        bool nativeReleased = false;
        Exception? failure = null;
        try
        {
            nint bytes = (nint)Property(payload, NativeConsResourceNames.ResourcePointer);
            for (int index = 0; index < PayloadBytes; index++) Marshal.WriteByte(bytes, index, 90);
            BitString binary = Binary(runtime, payload);
            object image = Property(provider.Provider, NativeConsResourceNames.Image);
            first = (IDisposable)New(NativeConsResourceNames.Environment, runtime, image);
            second = (IDisposable)New(NativeConsResourceNames.Environment, runtime, image);
            table = (IDisposable)New(NativeConsResourceNames.Table);
            Call(
                table,
                NativeConsResourceNames.Bind,
                runtime
            );
            nint callbacks = (nint)Property(table, NativeConsResourceNames.Pointer);
            nuint head = (nuint)Call(first, NativeConsResourceNames.Add, binary)!;
            nuint tail = (nuint)Call(first, NativeConsResourceNames.Add, Term.I(539))!;
            nuint cell = Make(
                callbacks,
                first,
                head,
                tail
            );
            NativeResourceLifetimeAccess.Check(cell != 0);
            Call(payload, NativeConsResourceNames.ReleaseNative);
            nativeReleased = true;
            nuint copy = Copy(callbacks, second, cell);
            NativeResourceLifetimeAccess.Check(copy != 0 && destroyed == 0);
            Call(first, NativeConsResourceNames.Clear);
            var copied = (Cons)Call(second, NativeConsResourceNames.Get, copy)!;
            NativeResourceLifetimeAccess.Check(copied.Head is BitString actual && actual.ToArray().SequenceEqual(Enumerable.Repeat((byte)90, PayloadBytes)) && copied.Tail.Equals(Term.I(539)));
            NativeResourceLifetimeAccess.Check(destroyed == 0);
            Call(second, NativeConsResourceNames.Clear);
            await ((Task)Property(payload, NativeConsResourceNames.Retired)).WaitAsync(Deadline);
            NativeResourceLifetimeAccess.Check(destroyed == 1);
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            if (!nativeReleased)
                try
                {
                    Call(payload, NativeConsResourceNames.ReleaseNative);
                }
                catch (Exception error)
                {
                    failure = Combine(failure, error);
                }
            foreach (IDisposable? env in new[] { first, second })
                if (env is not null)
                    try
                    {
                        Call(env, NativeConsResourceNames.Clear);
                    }
                    catch (Exception error)
                    {
                        failure = Combine(failure, error);
                    }
            foreach (IDisposable? owned in new[] { table, second, first })
                if (owned is not null)
                    try
                    {
                        owned.Dispose();
                    }
                    catch (Exception error)
                    {
                        failure = Combine(failure, error);
                    }
            try
            {
                await ((Task)Property(payload, NativeConsResourceNames.Retired)).WaitAsync(Deadline);
            }
            catch (Exception error)
            {
                failure = Combine(failure, error);
            }
            try
            {
                await ((Task)Call(provider.Bindings, NativeConsResourceNames.Retire)!).WaitAsync(Deadline);
            }
            catch (Exception error)
            {
                failure = Combine(failure, error);
            }
            GC.KeepAlive(callback);
        }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static Exception Combine(Exception? previous, Exception error)
        => previous is null ? error : new AggregateException(previous, error);

    private static object New(string type, params object[] arguments)
        => Activator.CreateInstance(
            typeof(ProcessRuntime).Assembly.GetType(type, true)!,
            Members,
            null,
            arguments,
            null
        )!;

    private static IDisposable Scope(object env)
        => (IDisposable)New(
            NativeConsResourceNames.Scope,
            New(NativeConsResourceNames.AllocationOwner),
            Property(env, NativeConsResourceNames.Failure)
        );

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nuint MakeCell(nint environment, nuint head, nuint tail);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nuint CopyTerm(nint environment, nuint value);

    private static nuint Make(
        nint table,
        object env,
        nuint head,
        nuint tail
    )
    {
        using var scope = Scope(env);
        nuint result = Marshal.GetDelegateForFunctionPointer<MakeCell>(Marshal.ReadIntPtr(table, NativeConsResourceNames.MakeCellSlot * IntPtr.Size))(
            (nint)Property(env, NativeConsResourceNames.Pointer), head, tail);
        Call(Property(env, NativeConsResourceNames.Failure), NativeConsResourceNames.ThrowPending);

        return result;
    }

    private static nuint Copy(nint table, object env, nuint source)
    {
        using var scope = Scope(env);
        nuint result = Marshal.GetDelegateForFunctionPointer<CopyTerm>(Marshal.ReadIntPtr(table, NativeConsResourceNames.CopySlot * IntPtr.Size))(
            (nint)Property(env, NativeConsResourceNames.Pointer), source);
        Call(Property(env, NativeConsResourceNames.Failure), NativeConsResourceNames.ThrowPending);

        return result;
    }
}
