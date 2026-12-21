using Erlang;
namespace Erlang.Tests;

internal static class InternalSystemCheckHostAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(InternalSystemCheckHostNames.Failure);
    }

    internal static ErlangFunction Body(ProcessRuntime runtime)
    {
        object?[] args = [runtime, InternalSystemCheckHostNames.Module, InternalSystemCheckHostNames.Function, 1, null];
        var type = typeof(ProcessRuntime).Assembly.GetType(InternalSystemCheckHostNames.NativeType, true)!;
        Require((bool)type.GetMethod(InternalSystemCheckHostNames.Capture, InternalSystemCheckHostNames.Flags)!.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }

    internal static async Task Initialize(ProcessRuntime runtime)
    {
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            (registry, scope) =>
        {
            var image = scope.Prepare(() => registry.PrepareBeam(
                InternalSystemCheckOriginalAccess.Resource(InternalSystemCheckOriginalNames.FacetBeam),
                new BeamDependencySelection([InternalSystemCheckHostNames.Module, InternalSystemCheckOriginalNames.Runtime])
            ));

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                Require(registry.PublishPreparedBeam([image]).Status == BeamPublicationStatus.Published);
                Require(ReferenceEquals(registry.SourceOwner(InternalSystemCheckHostNames.Module, InternalSystemCheckHostNames.Gather, 1), image));
            });
        }
        );
    }

    internal static Task BlockLane(ProcessRuntime runtime, TaskCompletionSource entered, ManualResetEventSlim release)
    {
        object dispatcher = typeof(ProcessRuntime).GetField(InternalSystemCheckHostNames.Dispatcher, InternalSystemCheckHostNames.Flags)!.GetValue(runtime)!;
        Action<int> body = lane =>
        {
            if (lane != InternalSystemCheckHostNames.HeldLane) return;
            entered.TrySetResult();
            if (!release.Wait(InternalSystemCheckHostNames.Deadline)) throw new TimeoutException(InternalSystemCheckHostNames.Failure);
        };
        object batch = dispatcher.GetType().GetMethod(InternalSystemCheckHostNames.Prepare, InternalSystemCheckHostNames.Flags)!.Invoke(dispatcher, [body])!;
        batch.GetType().GetMethod(InternalSystemCheckHostNames.Publish, InternalSystemCheckHostNames.Flags)!.Invoke(batch, null);

        return (Task)batch.GetType().GetProperty(InternalSystemCheckHostNames.Completion, InternalSystemCheckHostNames.Flags)!.GetValue(batch)!;
    }

    internal static IReadOnlyList<Term> Snapshot(ProcessContext context) => (IReadOnlyList<Term>)typeof(Mailbox).GetMethod(InternalSystemCheckHostNames.Snapshot, InternalSystemCheckHostNames.Flags)!.Invoke(context.Mailbox, null)!;

    internal static async Task WaitForAck(ProcessContext context)
    {
        long started = Environment.TickCount64;
        while (Environment.TickCount64 - started < InternalSystemCheckHostNames.Deadline.TotalMilliseconds)
        {
            var messages = Snapshot(context);
            if (messages.Count(value => value is ReferenceTerm) == 1) return;
            await Task.Delay(1);
        }
        throw new TimeoutException(InternalSystemCheckHostNames.Failure);
    }
}
