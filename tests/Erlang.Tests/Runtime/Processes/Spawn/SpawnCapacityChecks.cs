using System.Reflection;
using static Erlang.Term;
using static Erlang.Tests.MinimumHeapFlagNames;
using static Erlang.Tests.SpawnPolicyNames;

namespace Erlang.Tests;

internal static class SpawnCapacityChecks
{
    internal static async Task Capacity()
    {
        await using var runtime = new ProcessRuntime(maximumProcesses: ProcessTableHostParameters.SmallCapacity);
        int started = 0;
        runtime.Modules.Register(
            WorkerModule,
            Worker,
            0,
            (_, _) =>
        {
            Interlocked.Increment(ref started);

            return ValueTask.FromResult<Term>(Nil.Value);
        }
        );
        var aliases = (System.Collections.IDictionary)typeof(ProcessRuntime).GetField(Aliases, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(runtime)!;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holder = runtime.Spawn(async _ =>
        {
            await release.Task;

            return Nil.Value;
        });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        try
        {
            await actor.InvokeAsync(async context =>
            {
                Require(runtime.ProcessSnapshot().Count == runtime.ProcessLimit);
                var watch = runtime.Monitor(context, holder.Pid);
                var marker = Tuple(A(SpawnCapacityNames.Sentinel), context.Self);
                runtime.Send(context.Self, marker);
                var fun = await Call(
                    context,
                    MakeFun,
                    A(WorkerModule),
                    A(Worker),
                    I(0)
                );
                var monitor = Tuple(A(ProcessSpawnOptionNames.Monitor), List(A(ProcessSpawnOptionNames.Priority), Tuple(A(Alias), A(Explicit))));
                Term options = List(monitor);
                var node = A(runtime.Node);
                foreach (Term[] args in new Term[][]
                {
                    [fun, options],
                    [node, fun, options],
                    [A(WorkerModule), A(Worker), Nil.Value, options],
                    [node, A(WorkerModule), A(Worker), Nil.Value, options]
                })
                {
                    await Failure(context, args);
                    Require(aliases.Count == 0);
                    await Reply(context, args, ProcessTableHostNames.SystemLimit);
                    args[^1] = List(A(Invalid), monitor);
                    await Reply(context, args, ProcessSpawnOptionNames.BadOption);
                    args[^1] = List(Tuple(A(ProcessSpawnRequestNames.Reply), A(ProcessSpawnRequestNames.No)), monitor);
                    var silent = (ReferenceTerm)await Call(context, ProcessSpawnRequestNames.Function, args);
                    Require((await Call(context, Unalias, silent)).Equals(A(ErlangBooleanAtoms.False)));
                    Require(aliases.Count == 0 && context.Mailbox.Count == 1 && started == 0);
                }
                release.SetResult();
                await holder.Completion.WaitAsync(MinimumHeapFlagNames.Timeout);
                Require(marker.Equals(await context.ReceiveAsync<Term>(value => value, MinimumHeapFlagNames.Timeout)));
                Term down = Tuple(
                    A(Down),
                    watch,
                    A(Process),
                    holder.Pid,
                    A(Normal)
                );
                Require(down.Equals(await context.ReceiveAsync<Term>(value => value, MinimumHeapFlagNames.Timeout)));
                Require(context.Mailbox.Count == 0 && aliases.Count == 0);
                var success = (TupleTerm)await Call(
                    context,
                    ProcessSpawnOptionNames.Function,
                    fun,
                    options
                );
                Require(!holder.Pid.Equals(success.Items[0]));
                Require((await Call(context, Unalias, success.Items[1])).Equals(A(ErlangBooleanAtoms.True)));
                Term completed = Tuple(
                    A(Down),
                    success.Items[1],
                    A(Process),
                    success.Items[0],
                    A(Normal)
                );
                Require(completed.Equals(await context.ReceiveAsync<Term>(value => value, MinimumHeapFlagNames.Timeout)));
                Require(context.Mailbox.Count == 0 && aliases.Count == 0 && started == 1);

                return true;
            });
        }
        finally
        {
            release.TrySetResult();
            await holder.Completion.WaitAsync(MinimumHeapFlagNames.Timeout);
        }
    }

    private static async Task Failure(ProcessContext context, Term[] args)
    {
        try
        {
            await Call(context, ProcessSpawnOptionNames.Function, args);
            throw new InvalidOperationException(SpawnCapacityNames.Failure);
        }
        catch (ErlangException error)
        {
            Require(error.Reason.Equals(A(ProcessTableHostNames.SystemLimit)));
            Term info = Tuple(
                A(SpawnResourceValidationNames.ErrorInfo),
                new MapTerm([
                new(A(ProcessSpawnOptionNames.ErrorModule), A(ProcessSpawnOptionNames.ErrorFormatter))
            ])
            );
            Term metadata = args.Length == 4 ? List(info) : List(Tuple(A(SpawnPolicyNames.File), String(Source)), Tuple(A(Line), I(13508)), info);
            Require(((Cons)error.StackTraceTerm).Head.Equals(Tuple(
                A(MinimumHeapFlagNames.Module),
                A(ProcessSpawnOptionNames.Function),
                Cons.From(args),
                metadata
            )));
        }
    }

    private static async Task Reply(ProcessContext context, Term[] args, string reason)
    {
        var reference = (ReferenceTerm)await Call(context, ProcessSpawnRequestNames.Function, args);
        Term expected = Tuple(
            A(ProcessSpawnRequestNames.DefaultTag),
            reference,
            A(ProcessSpawnRequestNames.Error),
            A(reason)
        );
        Require(expected.Equals(await context.ReceiveAsync<Term>(item => expected.Equals(item) ? item : null, MinimumHeapFlagNames.Timeout)));
        Require((await Call(context, Unalias, reference)).Equals(A(ErlangBooleanAtoms.False)));
        Require((await Call(context, ProcessSpawnRequestNames.AbandonFunction, reference)).Equals(A(ErlangBooleanAtoms.False)));
    }

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            MinimumHeapFlagNames.Module,
            function,
            args
        );

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(SpawnCapacityNames.Failure);
    }
}
