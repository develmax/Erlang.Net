using Erlang;
namespace Erlang.Tests;

internal sealed class InternalProcessHostTarget : IAsyncDisposable
{
    private readonly ProcessRuntime runtime;
    private readonly TaskCompletionSource<ProcessContext> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ProcessHandle process;

    internal InternalProcessHostTarget(ProcessRuntime owner)
    {
        runtime = owner;
        process = runtime.Spawn(async context =>
        {
            ready.TrySetResult(context);
            await context.ReceiveAsync<Term>(term => term.Equals(Term.A(InternalProcessHostNames.Stop)) ? term : null);

            return Nil.Value;
        });
    }

    internal Task<ProcessContext> Ready => ready.Task;

    public async ValueTask DisposeAsync()
    {
        runtime.Send(process.Pid, Term.A(InternalProcessHostNames.Stop));
        await process.Completion.WaitAsync(InternalProcessHostNames.Deadline);
    }
}
