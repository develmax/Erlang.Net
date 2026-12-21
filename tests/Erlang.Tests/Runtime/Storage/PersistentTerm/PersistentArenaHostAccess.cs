using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Erlang.Tests;

internal static class PersistentArenaHostAccess
{
    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(PersistentArenaHostNames.Failure);
    }

    internal static object Create(ProcessRuntime runtime)
        => Activator.CreateInstance(
            typeof(ProcessRuntime).Assembly.GetType(PersistentArenaHostNames.StoreType, true)!,
            PersistentArenaHostNames.Members,
            null,
            [runtime],
            null
        )!;

    internal static object? Call(object owner, string name, params object?[] arguments)
    {
        try
        {
            return owner.GetType().GetMethod(name, PersistentArenaHostNames.Members)!.Invoke(owner, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
    }

    internal static long Number(object value, string property)
        => Convert.ToInt64(value.GetType().GetProperty(property, PersistentArenaHostNames.Members)!.GetValue(value));

    internal static object Info(object store, ProcessContext context) => Call(store, PersistentArenaHostNames.Info, context)!;

    internal static object Allocations(object store) => Call(store, PersistentArenaHostNames.Allocations)!;

    internal static Task Put(
        object store,
        ProcessContext context,
        Term key,
        Term value,
        bool newOnly = false
    )
        => ((ValueTask)Call(
            store,
            PersistentArenaHostNames.Put,
            context,
            key,
            value,
            newOnly
        )!).AsTask();

    internal static Task<bool> Erase(object store, ProcessContext context, Term key)
        => ((ValueTask<bool>)Call(
            store,
            PersistentArenaHostNames.Erase,
            context,
            key
        )!).AsTask();

    internal static Term Get(
        object store,
        ProcessContext context,
        Term key,
        Term? fallback = null
    )
        => (Term)Call(
            store,
            PersistentArenaHostNames.Get,
            context,
            key,
            fallback
        )!;

    internal static Term GetAll(object store, ProcessContext context)
        => (Term)Call(store, PersistentArenaHostNames.GetAll, context)!;

    internal static Task Reclaim(object store) => (Task)Call(store, PersistentArenaHostNames.Reclaim)!;

    internal static Task Close(object store) => (Task)Call(store, PersistentArenaHostNames.Close)!;

    internal static object Snapshot(object store) => Call(store, PersistentArenaHostNames.Snapshot)!;

    internal static TupleTerm[] Pairs(object read)
        => (TupleTerm[])Call(read, PersistentArenaHostNames.Pairs, CancellationToken.None)!;

    internal static void Dispose(object read) => ((IDisposable)read).Dispose();

    internal static void Empty(object store)
    {
        object report = Allocations(store);
        Require(Number(report, PersistentArenaHostNames.AllocatedPairs) == 0
            && Number(report, PersistentArenaHostNames.AllocatedTables) == 0
            && Number(report, PersistentArenaHostNames.AllocatedPairBytes) == 0
            && Number(report, PersistentArenaHostNames.AllocatedTableBytes) == 0);
    }
}
