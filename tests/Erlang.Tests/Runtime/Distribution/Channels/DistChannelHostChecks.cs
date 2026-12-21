namespace Erlang.Tests;

internal static class DistChannelHostChecks
{
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(DistChannelHostNames.Failure);
    }

    private static TupleTerm Handle(Term value)
    {
        Require(value is TupleTerm { Items.Count: 2 } t && t.Items[0].Equals(Term.A(DistChannelHostNames.Ok)) && t.Items[1] is TupleTerm { Items.Count: 2 } h && h.Items[0] is Integer && h.Items[1] is ResourceReferenceTerm);

        return (TupleTerm)((TupleTerm)value).Items[1];
    }

    internal static async Task Legacy()
    {
        await using var host = await DistChannelHost.Create();
        ProcessRuntime runtime = host.Runtime;
        await host.Controller!.InvokeAsync(async c =>
        {
            TupleTerm handle = runtime.DistributionPending.BeginPending(Term.A(DistChannelHostNames.Remote));
            runtime.DistributionPending.AdoptConnected(
                handle,
                c,
                DistributionCapabilityProfile429.Preferred,
                1
            );
            Require(handle.Items[1] is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.DistributionEntry });
            Require((await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Get,
                handle,
                Term.A(DistChannelHostNames.Size)
            )).Equals(Term.A(DistChannelHostNames.False)));
            _ = await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Input,
                handle,
                c.Self
            );
            Require((await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Put,
                handle,
                Nil.Value
            )).Equals(Term.A(DistChannelHostNames.Ok)));
            Require(DistributionInputAdapter.PutData(c, handle, new BitString(Array.Empty<byte>())).Equals(Term.A(DistChannelHostNames.Ok)));
            Require(await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Statistics,
                handle
            ) is TupleTerm { Items.Count: 4 });
            Require((await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Data,
                handle
            )).Equals(Term.A(DistChannelHostNames.None)));

            return true;
        });
    }

    internal static async Task Same()
    {
        await using var host = await DistChannelHost.Create();
        ProcessRuntime runtime = host.Runtime;
        Pid kernel = (await host.Kernel!.Ready).Self;
        await host.Controller!.InvokeAsync(async c =>
        {
            _ = runtime.DistributionPending.BeginPending(Term.A(DistChannelHostNames.Remote));
            TupleTerm handle = Handle(await DistChannelHost.CreateChannel(c, DistChannelHostNames.Remote, c.Self));
            Require((await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Get,
                handle,
                Term.A(DistChannelHostNames.Size)
            )).Equals(Term.A(DistChannelHostNames.False)));
            Require((await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Data,
                handle
            )).Equals(Term.A(DistChannelHostNames.None)));
            _ = await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Input,
                handle,
                c.Self
            );
            Require((await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Put,
                handle,
                Nil.Value
            )).Equals(Term.A(DistChannelHostNames.Ok)));
            runtime.Unregister(DistChannelHostNames.Kernel);
            try
            {
                Require((await runtime.Modules.Call(
                    c,
                    DistChannelHostNames.Runtime,
                    DistChannelHostNames.Get,
                    handle,
                    Term.A(DistChannelHostNames.Size)
                )).Equals(Term.A(DistChannelHostNames.False)));
            }
            finally
            {
                runtime.Register(DistChannelHostNames.Kernel, kernel);
            }
            _ = runtime.DistributionPending.BeginPending(Term.A(DistChannelHostNames.Other));
            Require((await DistChannelHost.CreateChannel(c, DistChannelHostNames.Other, c.Self)).Equals(Term.A(DistChannelHostNames.BadArgument)));

            return true;
        });
    }

    internal static async Task Cross()
    {
        foreach (bool kill in new[] { false, true })
        {
            await using var host = await DistChannelHost.Create();
            ProcessRuntime runtime = host.Runtime;
            ProcessContext target = await host.Controller!.Ready;
            _ = runtime.DistributionPending.BeginPending(Term.A(DistChannelHostNames.Remote));
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            Task<bool>? held = null;
            try
            {
                held = host.Controller!.InvokeAsync(async c =>
                {
                    entered.Set();
                    Require(release.Wait(DistChannelHostNames.Deadline));
                    try
                    {
                        await c.Mailbox.ReceiveAsync<Term>(_ => null, TimeSpan.Zero, c.Cancellation);
                    }
                    catch (OperationCanceledException) when (kill && c.Cancellation.IsCancellationRequested) { }

                    return true;
                });
                Require(entered.Wait(DistChannelHostNames.Deadline));
                ReferenceTerm reply = await host.Requester!.InvokeAsync(async c =>
                {
                    Term result = await DistChannelHost.CreateChannel(c, DistChannelHostNames.Remote, target.Self);
                    Require(result is TupleTerm { Items.Count: 2 } t && t.Items[0].Equals(Term.A(DistChannelHostNames.Message)) && t.Items[1] is ReferenceTerm);
                    var id = (ReferenceTerm)((TupleTerm)result).Items[1];
                    Require(await c.Mailbox.ReceiveAsync<Term>(v => v is TupleTerm x && x.Items[0].Equals(id) ? v : null, TimeSpan.Zero, c.Cancellation) is null);
                    if (kill) runtime.Exit(c, target.Self, Term.A(DistChannelHostNames.Kill));

                    return id;
                });
                release.Set();
                Require(await held);
                Term? response = await host.Requester!.InvokeAsync(async c => await c.Mailbox.ReceiveAsync<Term>(v => v is TupleTerm { Items.Count: 2 } t && t.Items[0].Equals(reply) ? v : null, DistChannelHostNames.Deadline, c.Cancellation));
                Require(response is TupleTerm responseTuple && (kill ? responseTuple.Items[1].Equals(Term.A(DistChannelHostNames.BadArgument)) : responseTuple.Items[1] is TupleTerm { Items.Count: 2 } h && h.Items[0] is Integer && h.Items[1] is ResourceReferenceTerm));
            }
            finally
            {
                release.Set();
                if (held is not null) await held;
            }
        }
    }

    internal static async Task Generation()
    {
        await using var host = await DistChannelHost.Create();
        ProcessRuntime runtime = host.Runtime;
        _ = runtime.DistributionPending.BeginPending(Term.A(DistChannelHostNames.Remote));
        TupleTerm stale = await host.Controller!.InvokeAsync(async c => Handle(await DistChannelHost.CreateChannel(c, DistChannelHostNames.Remote, c.Self)));
        await host.Controller!.DisposeAsync();
        await using var next = new RuntimeNodeFoundationHostActor(runtime);
        _ = runtime.DistributionPending.BeginPending(Term.A(DistChannelHostNames.Remote));
        await using var other = await DistChannelHost.Create();
        _ = other.Runtime.DistributionPending.BeginPending(Term.A(DistChannelHostNames.Remote));
        TupleTerm foreign = await other.Controller!.InvokeAsync(async c => Handle(await DistChannelHost.CreateChannel(c, DistChannelHostNames.Remote, c.Self)));
        await next.InvokeAsync(async c =>
        {
            TupleTerm current = Handle(await DistChannelHost.CreateChannel(c, DistChannelHostNames.Remote, c.Self));
            Require((await runtime.Modules.Call(
                c,
                DistChannelHostNames.Runtime,
                DistChannelHostNames.Get,
                current,
                Term.A(DistChannelHostNames.Size)
            )).Equals(Term.A(DistChannelHostNames.False)));
            foreach (Term invalid in new Term[] { stale, foreign, runtime.MakeReference(), current.Items[1], Term.Tuple(Term.I(-1), current.Items[1]) })
            {
                bool badarg = false;
                try
                {
                    await runtime.Modules.Call(
                        c,
                        DistChannelHostNames.Runtime,
                        DistChannelHostNames.Get,
                        invalid,
                        Term.A(DistChannelHostNames.Size)
                    );
                }
                catch (ErlangException error)
                {
                    badarg = error.Reason.Equals(Term.A(DistChannelHostNames.BadArgument));
                }
                catch (InvalidOperationException) when (ReferenceEquals(invalid, foreign))
                {
                    badarg = true;
                }
                Require(badarg);
            }

            return true;
        });
    }
}
