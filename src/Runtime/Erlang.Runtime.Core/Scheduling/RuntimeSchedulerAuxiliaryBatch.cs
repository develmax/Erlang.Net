namespace Erlang;

internal sealed class RuntimeSchedulerAuxiliaryBatch
{
    internal RuntimeActorDispatcher Owner { get; }
    internal RuntimeSchedulerAuxiliary[] Work { get; }
    internal Task Completion { get; }
    internal RuntimeSchedulerAuxiliaryState State;

    internal RuntimeSchedulerAuxiliaryBatch(RuntimeActorDispatcher owner, int capacity, Action<int> body)
    {
        Owner = owner;
        Work = Enumerable.Range(0, capacity).Select(_ => new RuntimeSchedulerAuxiliary(body)).ToArray();
        Completion = Task.WhenAll(Work.Select(work => work.Completion));
    }

    internal void Publish() => Owner.PublishAuxiliary420(this);

    internal void Abort(Exception error) => Owner.AbortAuxiliary420(this, error);
}
