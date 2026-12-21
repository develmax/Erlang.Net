namespace Erlang.Tests;

internal static class PersistentArenaWritersChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(2);
        object store = PersistentArenaHostAccess.Create(runtime);
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready1 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            async Task<bool> Write(ProcessContext context, int value, TaskCompletionSource ready)
            {
                ready.TrySetResult();
                await gate.Task;
                try
                {
                    await PersistentArenaHostAccess.Put(
                        store,
                        context,
                        Term.A(PersistentArenaHostNames.Key),
                        Term.I(value),
                        true
                    );

                    return true;
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
                {
                    return false;
                }
            }
            Task<bool> one = first.InvokeAsync(context => Write(context, 1, ready1));
            Task<bool> two = second.InvokeAsync(context => Write(context, 2, ready2));
            await Task.WhenAll(ready1.Task, ready2.Task);
            gate.TrySetResult();
            bool[] results = await Task.WhenAll(one, two);
            PersistentArenaHostAccess.Require(results.Count(value => value) == 1);
            await first.Invoke(context =>
            {
                object info = PersistentArenaHostAccess.Info(store, context);
                object allocations = PersistentArenaHostAccess.Allocations(store);
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Number(info, PersistentArenaHostNames.Count) == 1
                    && PersistentArenaHostAccess.Number(allocations, PersistentArenaHostNames.AllocatedPairs) == 1
                    && PersistentArenaHostAccess.Number(allocations, PersistentArenaHostNames.AllocatedTables) == 1
                    && PersistentArenaHostAccess.Get(store, context, Term.A(PersistentArenaHostNames.Key)).Equals(Term.I(results[0] ? 1 : 2)));

                return true;
            });
        }
        finally
        {
            gate.TrySetResult();
            await PersistentArenaHostAccess.Close(store);
        }
        PersistentArenaHostAccess.Empty(store);
    }
}
