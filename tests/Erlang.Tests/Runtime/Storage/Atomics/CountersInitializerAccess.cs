using System.Reflection;
using System.Runtime.ExceptionServices;
using Erlang;

namespace Erlang.Tests;

internal static class CountersInitializerAccess
{
    internal static async Task KillAndAssert(ProcessRuntime runtime, Action inspectUnderGate)
    {
        object gate = typeof(ProcessRuntime).GetField(CountersHostNames.RuntimeGate, CountersHostNames.Members)!.GetValue(runtime)!;
        CountersHostAccess.Require(!System.Threading.Monitor.IsEntered(gate));
        var processes = (Dictionary<Pid, ProcessContext>)typeof(ProcessRuntime)
            .GetField(CountersInitializerNames.Processes, CountersHostNames.Members)!.GetValue(runtime)!;
        MethodInfo prepare = typeof(ProcessRuntime).GetMethods(CountersHostNames.Members).Single(method =>
            method.Name == CountersInitializerNames.Prepare && method.GetParameters().Length == CountersInitializerNames.PrepareArguments);
        MethodInfo terminate = typeof(ProcessRuntime).GetMethods(CountersHostNames.Members).Single(method =>
            method.Name == CountersInitializerNames.Terminate && method.GetParameters().Length == CountersInitializerNames.TerminateArguments);
        while (true)
        {
            ProcessContext victim;
            lock (gate)
            {
                CountersHostAccess.Require(processes.TryGetValue(runtime.InitializationPid, out victim!));
            }
            object pending = Invoke(prepare, runtime, [victim, Term.A(CountersInitializerNames.Killed), null, null])!;
            Task task = (Task)pending.GetType().GetMethod(CountersInitializerNames.AsTask)!.Invoke(pending, null)!;
            await task;
            object? plan = task.GetType().GetProperty(CountersInitializerNames.Result)!.GetValue(task);
            Exception? primary = null;
            try
            {
                CountersHostAccess.Require(plan is not null);
                lock (gate)
                {
                    CountersHostAccess.Require(processes.TryGetValue(runtime.InitializationPid, out ProcessContext? current)
                        && ReferenceEquals(victim, current));
                    if (!(bool)Invoke(plan!.GetType().GetMethod(CountersInitializerNames.Current, CountersHostNames.Members)!, plan, [])!)
                        continue;
                    Invoke(terminate, runtime, [victim, Term.A(CountersInitializerNames.Killed), null, null, plan]);
                    inspectUnderGate();

                    return;
                }
            }
            catch (Exception error)
            {
                primary = error;
                throw;
            }
            finally
            {
                try
                {
                    if (plan is IAsyncDisposable owner) await owner.DisposeAsync();
                }
                catch (Exception cleanup) when (primary is not null)
                {
                    throw new AggregateException(primary, cleanup);
                }
            }
        }
    }

    private static object? Invoke(MethodInfo method, object owner, object?[] arguments)
    {
        try
        {
            return method.Invoke(owner, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }
}
