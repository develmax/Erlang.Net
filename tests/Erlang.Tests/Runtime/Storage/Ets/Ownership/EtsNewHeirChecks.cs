using Erlang;
namespace Erlang.Tests;

internal static class EtsNewHeirChecks
{
    private static void Register(ProcessRuntime r)
    {
        RuntimeNativePrimitiveProviders.Register(r, r.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsHeir419.Register(r, r.Modules);
    }

    private static ValueTask<Term> Call(
        ProcessRuntime r,
        ProcessContext c,
        string f,
        params Term[] a
    ) => r.Modules.Call(
        c,
        EtsHeirHostNames.Ets,
        f,
        a
    );

    internal static async Task Lifetime()
    {
        foreach (int mode in new[] { 0, 1, 2 })
        {
            await using var r = new ProcessRuntime();
            Register(r);
            object storage = EtsFoundationAccess.Get(r);
            await using var owner = new RuntimeNodeFoundationHostActor(r);
            await using var heir = new RuntimeNodeFoundationHostActor(r);
            Term first = Term.Tuple(Term.A(EtsNewHeirNames.Data), Term.I(EtsHeirHostNames.Value));
            Term last = Term.Tuple(Term.A(EtsNewHeirNames.Last), Term.List(Term.I(EtsHeirHostNames.Value)));
            Term table = await owner.InvokeAsync(async c =>
            {
                Term tail = mode == 0 ? Term.Tuple(Term.A(EtsHeirHostNames.Heir), heir.Process.Pid, last) : mode == 1 ? Term.Tuple(Term.A(EtsHeirHostNames.Heir), heir.Process.Pid) : Term.Tuple(Term.A(EtsHeirHostNames.Heir), Term.A(EtsHeirHostNames.None));
                Term id = await Call(
                    r,
                    c,
                    EtsHeirHostNames.New,
                    Term.A(EtsNewHeirNames.Table),
                    Term.List(
                        Term.A(EtsHeirHostNames.Named),
                        Term.A(EtsHeirHostNames.Private),
                        Term.Tuple(Term.A(EtsHeirHostNames.Heir), heir.Process.Pid, first),
                        tail
                    )
                );
                _ = await Call(
                    r,
                    c,
                    EtsHeirHostNames.Insert,
                    id,
                    Term.Tuple(Term.I(EtsHeirHostNames.Key), Term.I(EtsHeirHostNames.Value))
                );

                return id;
            });
            ReferenceTerm monitor = await heir.Invoke(c => r.Monitor(c, owner.Process.Pid));
            await heir.InvokeAsync(async c =>
            {
                r.Exit(c, owner.Process.Pid, Term.A(EtsHeirHostNames.Kill));
                Term? observed = await c.Mailbox.ReceiveAsync<Term>(
                    v => v is TupleTerm t && t.Items.Count > 0 && (t.Items[0].Equals(Term.A(EtsHeirHostNames.Transfer)) || t.Items[0].Equals(Term.A(EtsHeirHostNames.Down))) ? v : null,
                    EtsHeirHostNames.Deadline,
                    c.Cancellation
                );
                if (mode == 0)
                {
                    EtsFoundationAccess.Require(observed is TupleTerm { Items.Count: 4 } transfer && transfer.Items[1].Equals(table) && transfer.Items[2].Equals(owner.Process.Pid) && transfer.Items[3].Equals(last) && !ReferenceEquals(transfer.Items[3], last));
                    observed = await c.Mailbox.ReceiveAsync<Term>(
                        v => v is TupleTerm { Items.Count: 5 } t && t.Items[0].Equals(Term.A(EtsHeirHostNames.Down)) ? v : null,
                        EtsHeirHostNames.Deadline,
                        c.Cancellation
                    );
                }
                EtsFoundationAccess.Require(observed is TupleTerm { Items.Count: 5 } down && down.Items[1].Equals(monitor));
                EtsFoundationAccess.Require(await c.Mailbox.ReceiveAsync<Term>(
                    v => v is TupleTerm { Items.Count: 4 } t && t.Items[0].Equals(Term.A(EtsHeirHostNames.Transfer)) ? v : null,
                    TimeSpan.Zero,
                    c.Cancellation
                ) is null);
                if (mode == 2) EtsFoundationAccess.Require((await Call(
                    r,
                    c,
                    EtsHeirHostNames.Whereis,
                    table
                )).Equals(Term.A(EtsNewHeirNames.Undefined)));
                else
                {
                    EtsFoundationAccess.Require((await Call(
                        r,
                        c,
                        EtsHeirHostNames.Lookup,
                        table,
                        Term.I(EtsHeirHostNames.Key)
                    )).Equals(Term.List(Term.Tuple(Term.I(EtsHeirHostNames.Key), Term.I(EtsHeirHostNames.Value)))));
                    _ = await Call(
                        r,
                        c,
                        EtsHeirHostNames.Delete,
                        table
                    );
                }

                return true;
            });
            await owner.Process.Completion.WaitAsync(EtsHeirHostNames.Deadline);
            EtsFoundationAccess.Empty(storage);
        }
    }

    internal static async Task Rollback()
    {
        await using var r = new ProcessRuntime();
        Register(r);
        object storage = EtsFoundationAccess.Get(r);
        await using var owner = new RuntimeNodeFoundationHostActor(r);
        await using var heir = new RuntimeNodeFoundationHostActor(r);
        await owner.InvokeAsync(async c =>
        {
            Term name = Term.A(EtsNewHeirNames.Table);
            Term named = Term.A(EtsHeirHostNames.Named);
            Term table = await Call(
                r,
                c,
                EtsHeirHostNames.New,
                name,
                Term.List(named)
            );
            var before = EtsFoundationAccess.Snapshot(storage);
            try
            {
                Term gift = Term.Tuple(Term.A(EtsNewHeirNames.Data), Term.List(Term.I(EtsHeirHostNames.Value)));
                bool failed = false;
                try
                {
                    _ = await Call(
                        r,
                        c,
                        EtsHeirHostNames.New,
                        name,
                        Term.List(named, Term.Tuple(Term.A(EtsHeirHostNames.Heir), heir.Process.Pid, gift))
                    );
                }
                catch (ErlangException e)
                {
                    failed = e.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
                }
                EtsFoundationAccess.Require(failed && before.Equals(EtsFoundationAccess.Snapshot(storage)));
                // Invalid earlier heir must not be ignored when a later valid none would win.
                failed = false;
                try
                {
                    _ = await Call(
                        r,
                        c,
                        EtsHeirHostNames.New,
                        name,
                        Term.List(
                            Term.Tuple(Term.A(EtsHeirHostNames.Heir), Term.A(EtsNewHeirNames.BadHeir)),
                            Term.Tuple(Term.A(EtsHeirHostNames.Heir), Term.A(EtsHeirHostNames.None))
                        )
                    );
                }
                catch (ErlangException e)
                {
                    failed = e.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
                }
                EtsFoundationAccess.Require(failed && before.Equals(EtsFoundationAccess.Snapshot(storage)));
            }
            finally
            {
                _ = await Call(
                    r,
                    c,
                    EtsHeirHostNames.Delete,
                    table
                );
            }

            return true;
        });
        EtsFoundationAccess.Empty(storage);
    }
}
