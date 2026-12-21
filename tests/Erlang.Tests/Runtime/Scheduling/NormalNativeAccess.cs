using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Erlang.Tests;

internal static class NormalNativeAccess
{
    internal static IDisposable Enter(ProcessContext context)
        => (IDisposable)Call(context.Runtime, NormalNativeNames.Enter, context)!;

    internal static async Task<IDisposable> Barrier(ProcessContext context)
    {
        object pending = Call(context.Runtime, NormalNativeNames.Acquire, context)!;
        var task = (Task)Call(pending, NormalNativeNames.AsTask)!;
        await task;

        return (IDisposable)task.GetType().GetProperty(NormalNativeNames.Result)!.GetValue(task)!;
    }

    internal static object? Call(object target, string method, params object[] arguments)
    {
        try
        {
            return target.GetType().GetMethod(method, NormalNativeNames.Members)!.Invoke(target, arguments);
        }
        catch (TargetInvocationException failure) when (failure.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
    }

    internal static (int Active, int Queued) Counts(ProcessRuntime runtime)
    {
        object dispatcher = Dispatcher(runtime);
        object gate = dispatcher.GetType().GetField(NormalNativeNames.Gate, NormalNativeNames.Members)!.GetValue(dispatcher)!;
        lock (gate)
        {
            int active = (int)dispatcher.GetType().GetField(NormalNativeNames.Active, NormalNativeNames.Members)!.GetValue(dispatcher)!;
            object queue = dispatcher.GetType().GetField(NormalNativeNames.Queue, NormalNativeNames.Members)!.GetValue(dispatcher)!;
            int count = (int)queue.GetType().GetProperty(NormalNativeNames.Count)!.GetValue(queue)!;

            return (active, count);
        }
    }

    internal static async Task WaitCounts(ProcessRuntime runtime, int active, int queued)
    {
        using var timeout = new CancellationTokenSource(NormalNativeNames.Deadline);
        while (Counts(runtime) != (active, queued)) await Task.Delay(1, timeout.Token);
    }

    internal static Task Auxiliary(ProcessRuntime runtime, Action<int> body)
    {
        object batch = Call(Dispatcher(runtime), NormalNativeNames.PrepareAuxiliary, body)!;
        Call(batch, NormalNativeNames.Publish);

        return (Task)batch.GetType().GetProperty(NormalNativeNames.Completion, NormalNativeNames.Members)!.GetValue(batch)!;
    }

    internal static Task Close(ProcessRuntime runtime)
        => (Task)Call(runtime.Modules, NormalNativeNames.Close)!;

    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(NormalNativeNames.Failure);
    }

    private static object Dispatcher(ProcessRuntime runtime)
        => runtime.GetType().GetField(NormalNativeNames.Dispatcher, NormalNativeNames.Members)!.GetValue(runtime)!;
}
