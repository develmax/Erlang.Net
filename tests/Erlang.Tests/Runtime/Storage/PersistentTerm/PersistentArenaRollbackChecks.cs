namespace Erlang.Tests;

internal static class PersistentArenaRollbackChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var foreign = new ProcessRuntime(1);
        object store = PersistentArenaHostAccess.Create(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        try
        {
            await actor.InvokeAsync(async context =>
            {
                Term key = Term.A(PersistentArenaHostNames.Key);
                await PersistentArenaHostAccess.Put(
                    store,
                    context,
                    key,
                    Term.I(1)
                );
                object before = PersistentArenaHostAccess.Info(store, context);
                object allocations = PersistentArenaHostAccess.Allocations(store);
                object known = IdentifierLifetimeHostAccess.Known(runtime);
                object reservations = known.GetType().GetField(PersistentEpochHostNames.Reservations,
                    PersistentArenaHostNames.Members)!.GetValue(known)!;
                long epochsBefore = PersistentArenaHostAccess.Number(reservations, PersistentArenaHostNames.Count);
                var prefix = runtime.ReferenceResources.CreateBinary(PersistentArenaHostNames.ResourceBytes);
                bool refused = false;
                try
                {
                    await PersistentArenaHostAccess.Put(
                        store,
                        context,
                        key,
                        Term.Tuple(
                            prefix,
                            new Pid(PersistentEpochHostNames.RollbackNode, 1, PersistentEpochHostNames.Creation),
                            new FunctionTerm(0, (_, _) => ValueTask.FromResult<Term>(Nil.Value))
                        )
                    );
                }
                catch (NotSupportedException)
                {
                    refused = true;
                }
                PersistentArenaHostAccess.Require(refused && epochsBefore == PersistentArenaHostAccess.Number(reservations, PersistentArenaHostNames.Count)
                    && before.Equals(PersistentArenaHostAccess.Info(store, context))
                    && allocations.Equals(PersistentArenaHostAccess.Allocations(store))
                    && PersistentArenaHostAccess.Get(store, context, key).Equals(Term.I(1)));
                bool conflict = false;
                try
                {
                    await PersistentArenaHostAccess.Put(
                        store,
                        context,
                        key,
                        Term.I(2),
                        true
                    );
                }
                catch (ErlangException error)
                {
                    conflict = error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
                }
                PersistentArenaHostAccess.Require(conflict && before.Equals(PersistentArenaHostAccess.Info(store, context)));

                return true;
            });
            await other.Invoke(context =>
            {
                bool refused = false;
                try
                {
                    _ = PersistentArenaHostAccess.Get(store, context, Term.A(PersistentArenaHostNames.Key));
                }
                catch (ArgumentException)
                {
                    refused = true;
                }
                PersistentArenaHostAccess.Require(refused);

                return true;
            });
            await actor.InvokeAsync(async context =>
            {
                object before = PersistentArenaHostAccess.Allocations(store);
                object known = IdentifierLifetimeHostAccess.Known(runtime);
                object reservations = known.GetType().GetField(PersistentEpochHostNames.Reservations,
                    PersistentArenaHostNames.Members)!.GetValue(known)!;
                long epochsBefore = PersistentArenaHostAccess.Number(reservations, PersistentArenaHostNames.Count);
                ((CancellationTokenSource)typeof(ProcessContext).GetProperty(PersistentArenaHostNames.Stop,
                    PersistentArenaHostNames.Members)!.GetValue(context)!).Cancel();
                bool refused = false;
                try
                {
                    await PersistentArenaHostAccess.Put(
                        store,
                        context,
                        Term.A(PersistentArenaHostNames.Key),
                        Term.I(3)
                    );
                }
                catch (OperationCanceledException)
                {
                    refused = true;
                }
                PersistentArenaHostAccess.Require(refused && epochsBefore == PersistentArenaHostAccess.Number(reservations, PersistentArenaHostNames.Count)
                    && before.Equals(PersistentArenaHostAccess.Allocations(store)));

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
