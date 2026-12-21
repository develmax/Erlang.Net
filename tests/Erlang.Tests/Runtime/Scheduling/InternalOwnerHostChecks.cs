namespace Erlang.Tests;

internal static class InternalOwnerHostChecks
{
    private static ErlangFunction Body(ProcessRuntime owner, string name, int arity)
    {
        object?[] args = [owner, InternalOwnerOriginalNames.Internal, name, arity, null];
        bool found = (bool)typeof(ProcessRuntime).Assembly.GetType(InternalOwnerHostNames.Type, true)!
            .GetMethod(InternalOwnerHostNames.Capture, InternalOwnerHostNames.Static)!.Invoke(null, args)!;
        InternalOwnerOriginalAccess.Require(found);

        return (ErlangFunction)args[^1]!;
    }

    internal static async Task Reset()
    {
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object store = PersistentTermHostAccess.Store(runtime);
        ErlangFunction reset = Body(runtime, InternalOwnerHostNames.Erase, 0);
        object? snapshot = null;
        Term key = Term.A(InternalOwnerHostNames.Key);
        Term original = Term.Tuple(Term.I(419), new BitString(new byte[] { 4, 1, 9 }));
        try
        {
            await actor.InvokeAsync(async context =>
            {
                await PersistentTermHostAccess.Put(
                    store,
                    context,
                    key,
                    original
                );
                snapshot = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Snapshot)!;
                InternalOwnerOriginalAccess.Require((await reset(context, [])).Equals(Term.A(InternalOwnerHostNames.True)));
                InternalOwnerOriginalAccess.Require(PersistentTermHostAccess.Call(store, PersistentTermHostNames.GetAll, context) is Nil);
                object report = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!;
                InternalOwnerOriginalAccess.Require(PersistentArenaHostAccess.Number(report, PersistentTermHostNames.Payloads) == 1);
                var retained = (TupleTerm?[])PersistentTermHostAccess.Call(snapshot, PersistentTermHostNames.Materialize, CancellationToken.None)!;
                InternalOwnerOriginalAccess.Require(retained.Length == 1 && retained[0]!.Items[0].Equals(key) && retained[0]!.Items[1].Equals(original));
                await PersistentTermHostAccess.Put(
                    store,
                    context,
                    key,
                    Term.I(420)
                );
                InternalOwnerOriginalAccess.Require(PersistentArenaHostAccess.Number(PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!, PersistentTermHostNames.Payloads) == 2);
                ((IDisposable)snapshot).Dispose();
                snapshot = null;
                InternalOwnerOriginalAccess.Require(PersistentArenaHostAccess.Number(PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!, PersistentTermHostNames.Payloads) == 1);
                _ = await reset(context, []);
                InternalOwnerOriginalAccess.Require(PersistentArenaHostAccess.Number(PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!, PersistentTermHostNames.Payloads) == 0);

                return true;
            });
            await using var foreign = new ProcessRuntime();
            await using var foreignActor = new RuntimeNodeFoundationHostActor(foreign);
            await foreignActor.InvokeAsync(async context =>
            {
                bool rejected = false;
                try
                {
                    _ = await reset(context, []);
                }
                catch (InvalidOperationException)
                {
                    rejected = true;
                }
                InternalOwnerOriginalAccess.Require(rejected);

                return true;
            });
        }
        finally
        {
            (snapshot as IDisposable)?.Dispose();
        }
    }

    internal static async Task Cursor()
    {
        await using var runtime = new ProcessRuntime(maximumProcesses: InternalOwnerHostNames.Capacity);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ErlangFunction next = Body(runtime, InternalOwnerHostNames.Next, 1);
        await actor.InvokeAsync(async context =>
        {
            var expected = runtime.ProcessSnapshot().ToHashSet();
            var actual = new HashSet<Pid>();
            int cursor = 0;
            while (true)
            {
                Term result = await next(context, [Term.I(cursor)]);
                if (result.Equals(Term.A(InternalOwnerHostNames.None))) break;
                InternalOwnerOriginalAccess.Require(result is TupleTerm { Items.Count: 2 });
                var batch = (TupleTerm)result;
                int following = (int)((Integer)batch.Items[0]).Value;
                InternalOwnerOriginalAccess.Require(following > cursor && following <= InternalOwnerHostNames.Capacity);
                foreach (Term pid in Cons.Items(batch.Items[1]))
                    InternalOwnerOriginalAccess.Require(pid is Pid identity && actual.Add(identity));
                cursor = following;
            }
            InternalOwnerOriginalAccess.Require(cursor == InternalOwnerHostNames.Capacity && expected.SetEquals(actual));

            return true;
        });
    }
}
