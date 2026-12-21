namespace Erlang.Tests;

internal static class PersistentArenaSlotsChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(1);
        object store = PersistentArenaHostAccess.Create(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        try
        {
            await actor.InvokeAsync(async context =>
            {
                var colliding = new List<Term>();
                for (int value = 0; value < PersistentArenaHostNames.SlotSearchLimit && colliding.Count < 3; value++)
                {
                    Term key = Term.I(value);
                    ulong hash = (ulong)PersistentArenaHostAccess.Call(store, PersistentArenaHostNames.Hash, key)!;
                    if ((hash & (PersistentArenaHostNames.InitialCapacity - 1)) == PersistentArenaHostNames.WrapSlot)
                        colliding.Add(key);
                }
                PersistentArenaHostAccess.Require(colliding.Count == 3);
                for (int index = 0; index < colliding.Count; index++)
                    await PersistentArenaHostAccess.Put(
                        store,
                        context,
                        colliding[index],
                        Term.I(index)
                    );

                Term[] Keys() => Cons.Items(PersistentArenaHostAccess.GetAll(store, context))
                    .Select(pair => ((TupleTerm)pair).Items[0]).ToArray();
                PersistentArenaHostAccess.Require(Keys().SequenceEqual([colliding[0], colliding[2], colliding[1]]));
                await PersistentArenaHostAccess.Put(
                    store,
                    context,
                    colliding[1],
                    Term.I(416)
                );
                PersistentArenaHostAccess.Require(Keys().SequenceEqual([colliding[0], colliding[2], colliding[1]]));
                PersistentArenaHostAccess.Require(await PersistentArenaHostAccess.Erase(store, context, colliding[0]));
                PersistentArenaHostAccess.Require(Keys().SequenceEqual([colliding[1], colliding[2]]));
                for (int index = 0; index < PersistentArenaHostNames.AddedKeys; index++)
                    await PersistentArenaHostAccess.Put(
                        store,
                        context,
                        Term.I(PersistentArenaHostNames.AddedKeyBase + index),
                        Term.I(index)
                    );
                object grown = PersistentArenaHostAccess.Info(store, context);
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Number(grown, PersistentArenaHostNames.Capacity)
                    == PersistentArenaHostNames.GrownCapacity);
                for (int index = 0; index < PersistentArenaHostNames.AddedKeys; index++)
                    PersistentArenaHostAccess.Require(await PersistentArenaHostAccess.Erase(store, context,
                        Term.I(PersistentArenaHostNames.AddedKeyBase + index)));
                object final = PersistentArenaHostAccess.Info(store, context);
                object allocation = PersistentArenaHostAccess.Allocations(store);
                PersistentArenaHostAccess.Require(PersistentArenaHostAccess.Number(final, PersistentArenaHostNames.Capacity)
                        == PersistentArenaHostNames.InitialCapacity
                    && PersistentArenaHostAccess.Number(final, PersistentArenaHostNames.Count) == 2
                    && PersistentArenaHostAccess.Number(allocation, PersistentArenaHostNames.AllocatedPairs) == 2
                    && PersistentArenaHostAccess.Number(allocation, PersistentArenaHostNames.AllocatedTables) == 1
                    && PersistentArenaHostAccess.Get(store, context, colliding[1]).Equals(Term.I(416))
                    && PersistentArenaHostAccess.Get(store, context, colliding[2]).Equals(Term.I(2)));

                return true;
            });
        }
        finally
        {
            await PersistentArenaHostAccess.Close(store);
        }
        PersistentArenaHostAccess.Empty(store);
    }
}
