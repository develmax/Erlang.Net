namespace Erlang;

internal sealed class RuntimeSchedulerAuxiliary
{
    private readonly Action<int> body;
    internal ProcessRuntime? ResourceRuntime536 { get; }
    internal bool IsDriverTurn422 { get; init; }
    internal bool IsPortTask { get; init; }
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal LinkedListNode<RuntimeSchedulerAuxiliary> Node { get; }
    internal Task Completion => completion.Task;

    internal RuntimeSchedulerAuxiliary(Action<int> body)
    {
        this.body = body;
        Node = new(this);
    }

    internal RuntimeSchedulerAuxiliary(Action<int> body, ProcessRuntime resourceRuntime) : this(body)
    {
        ResourceRuntime536 = resourceRuntime;
    }

    internal void Execute(int lane)
    {
        try
        {
            body(lane);
            completion.TrySetResult();
        }
        catch (Exception error)
        {
            completion.TrySetException(error);
        }
    }

    internal void Fail(Exception error) => completion.TrySetException(error);
}
