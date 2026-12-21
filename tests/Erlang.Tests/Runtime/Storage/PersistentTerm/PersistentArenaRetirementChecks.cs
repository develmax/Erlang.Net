namespace Erlang.Tests;

internal static class PersistentArenaRetirementChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(1);
        object store = PersistentArenaHostAccess.Create(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object? held = null;
        try
        {
            await actor.InvokeAsync(async context =>
            {
                Term key = Term.A(PersistentArenaHostNames.Key);
                Term old = Term.Tuple(new BitString(new byte[8192]), Term.List(Term.I(1), Term.I(2)));
                await PersistentArenaHostAccess.Put(
                    store,
                    context,
                    key,
                    old
                );
                object before = PersistentArenaHostAccess.Info(store, context);
                held = PersistentArenaHostAccess.Snapshot(store);
                await PersistentArenaHostAccess.Put(
                    store,
                    context,
                    key,
                    Term.I(3)
                );
                object current = PersistentArenaHostAccess.Info(store, context);
                object retained = PersistentArenaHostAccess.Allocations(store);
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Number(current, PersistentArenaHostNames.Count) == 1
                    && PersistentArenaHostAccess.Number(retained, PersistentArenaHostNames.AllocatedPairs) == 2
                    && PersistentArenaHostAccess.Number(retained, PersistentArenaHostNames.AllocatedTables) == 2
                    && PersistentArenaHostAccess.Number(retained, PersistentArenaHostNames.AllocatedPairBytes)
                        == PersistentArenaHostAccess.Number(before, PersistentArenaHostNames.PairBytes)
                            + PersistentArenaHostAccess.Number(current, PersistentArenaHostNames.PairBytes)
                    && PersistentArenaHostAccess.Number(current, PersistentArenaHostNames.Memory)
                        == PersistentArenaHostAccess.Number(current, PersistentArenaHostNames.TableBytes)
                            + PersistentArenaHostAccess.Number(current, PersistentArenaHostNames.PairBytes));
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Pairs(held!).Single().Items[1].Equals(old));
                PersistentArenaHostAccess.Require(await PersistentArenaHostAccess.Erase(store, context, key));
                object empty = PersistentArenaHostAccess.Info(store, context);
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Number(empty, PersistentArenaHostNames.Count) == 0
                    && PersistentArenaHostAccess.Number(empty, PersistentArenaHostNames.PairBytes) == 0
                    && PersistentArenaHostAccess.Number(empty, PersistentArenaHostNames.Memory)
                        == PersistentArenaHostAccess.Number(empty, PersistentArenaHostNames.TableBytes)
                    && PersistentArenaHostAccess.Number(PersistentArenaHostAccess.Allocations(store), PersistentArenaHostNames.AllocatedPairs) == 1);
                PersistentArenaHostAccess.Dispose(held!);
                held = null;
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Number(PersistentArenaHostAccess.Allocations(store), PersistentArenaHostNames.AllocatedPairs) == 0);
                await PersistentArenaHostAccess.Put(
                    store,
                    context,
                    key,
                    Term.Tuple(Term.I(7))
                );
                held = PersistentArenaHostAccess.Snapshot(store);
                await PersistentArenaHostAccess.Close(store);
                Task reclamation = PersistentArenaHostAccess.Reclaim(store);
                PersistentArenaHostAccess.Require(!reclamation.IsCompleted);
                object afterClose = PersistentArenaHostAccess.Allocations(store);
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Number(afterClose, PersistentArenaHostNames.AllocatedPairs) == 1
                    && PersistentArenaHostAccess.Number(afterClose, PersistentArenaHostNames.AllocatedTables) == 1
                    && PersistentArenaHostAccess.Pairs(held!).Single().Items[1].Equals(Term.Tuple(Term.I(7))));
                bool refused = false;
                try
                {
                    _ = PersistentArenaHostAccess.Get(store, context, key);
                }
                catch (ObjectDisposedException)
                {
                    refused = true;
                }
                PersistentArenaHostAccess.Require(refused);
                PersistentArenaHostAccess.Dispose(held!);
                held = null;
                await reclamation;
                PersistentArenaHostAccess.Empty(store);

                return true;
            });
        }
        finally
        {
            if (held is not null) PersistentArenaHostAccess.Dispose(held);
            await PersistentArenaHostAccess.Close(store);
        }
    }
}
