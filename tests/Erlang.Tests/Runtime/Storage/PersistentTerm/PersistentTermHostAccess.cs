using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Erlang.Tests;

internal static class PersistentTermHostAccess
{
    internal static object Store(ProcessRuntime runtime)
        => typeof(ProcessRuntime).GetProperty(PersistentTermHostNames.Property, PersistentTermHostNames.Members)!.GetValue(runtime)!;

    internal static object? Call(object store, string method, params object?[] arguments)
    {
        MethodInfo selected = store.GetType().GetMethods(PersistentTermHostNames.Members)
            .Single(candidate => candidate.Name == method && candidate.GetParameters().Length == arguments.Length);
        try
        {
            return selected.Invoke(store, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    internal static Task<Term> Put(
        object store,
        ProcessContext context,
        Term key,
        Term value,
        bool newOnly = false
    )
        => ((ValueTask<Term>)Call(
            store,
            PersistentTermHostNames.Put,
            context,
            key,
            value,
            newOnly
        )!).AsTask();

    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(PersistentTermHostNames.Failure);
    }
}
