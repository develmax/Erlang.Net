using System.Reflection;
using Erlang;
namespace Erlang.Tests;

internal static class EtsHeirHostChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsHeirHostNames.Failure);
    }

    private static void Register(ProcessRuntime runtime)
    {
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsHeir419.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsRename418.Register(runtime, runtime.Modules);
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

    private static Term Gift() => Term.Tuple(Term.A(EtsHeirHostNames.Data), Term.List(Term.I(EtsHeirHostNames.Value)));

    private static bool Tag(Term value, string tag) => value is TupleTerm tuple && tuple.Items.Count > 0 && tuple.Items[0].Equals(Term.A(tag));

    private static Task<Term?> Receive(ProcessContext context, string tag, TimeSpan timeout) => context.Mailbox.ReceiveAsync<Term>(value => Tag(value, tag) ? value : null, timeout, context.Cancellation).AsTask();

    private static async Task BadArgument(Func<Task<Term>> operation)
    {
        bool failed = false;
        try
        {
            await operation();
        }
        catch (ErlangException e)
        {
            failed = e.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
        }
        Require(failed);
    }

    internal static async Task Lifetime()
    {
        foreach (bool message in new[] { true, false })
        {
            await using var runtime = new ProcessRuntime();
            Register(runtime);
            await using var owner = new RuntimeNodeFoundationHostActor(runtime);
            await using var heir = new RuntimeNodeFoundationHostActor(runtime);
            Term table = await owner.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.New,
                Term.A(EtsHeirHostNames.Table),
                Term.List(Term.A(EtsHeirHostNames.Named), Term.A(EtsHeirHostNames.Private))
            ));
            Term gift = Gift();
            await owner.InvokeAsync(async c =>
            {
                _ = await Call(
                    runtime,
                    c,
                    EtsHeirHostNames.Insert,
                    table,
                    Term.Tuple(Term.I(EtsHeirHostNames.Key), Term.I(EtsHeirHostNames.Value))
                );

                return await Call(
                    runtime,
                    c,
                    EtsHeirHostNames.Setopts,
                    table,
                    message ? Term.Tuple(Term.A(EtsHeirHostNames.Heir), heir.Process.Pid, gift) : Term.Tuple(Term.A(EtsHeirHostNames.Heir), heir.Process.Pid)
                );
            });
            ReferenceTerm monitor = await heir.Invoke(c => runtime.Monitor(c, owner.Process.Pid));
            await heir.InvokeAsync(async c =>
            {
                runtime.Exit(c, owner.Process.Pid, Term.A(EtsHeirHostNames.Kill));
                Term? first = await c.Mailbox.ReceiveAsync<Term>(
                    v => Tag(v, EtsHeirHostNames.Transfer) || Tag(v, EtsHeirHostNames.Down) ? v : null,
                    EtsHeirHostNames.Deadline,
                    c.Cancellation
                );
                if (message)
                {
                    Require(first is TupleTerm { Items.Count: 4 } transfer && transfer.Items[0].Equals(Term.A(EtsHeirHostNames.Transfer)) && transfer.Items[1].Equals(table) && transfer.Items[2].Equals(owner.Process.Pid) && transfer.Items[3].Equals(gift) && !ReferenceEquals(transfer.Items[3], gift));
                    first = await Receive(c, EtsHeirHostNames.Down, EtsHeirHostNames.Deadline);
                }
                Require(first is TupleTerm { Items.Count: 5 } down && down.Items[0].Equals(Term.A(EtsHeirHostNames.Down)) && down.Items[1].Equals(monitor));
                Require(await Receive(c, EtsHeirHostNames.Transfer, TimeSpan.Zero) is null);
                Require((await Call(
                    runtime,
                    c,
                    EtsHeirHostNames.Lookup,
                    table,
                    Term.I(EtsHeirHostNames.Key)
                )).Equals(Term.List(Term.Tuple(Term.I(EtsHeirHostNames.Key), Term.I(EtsHeirHostNames.Value)))));
                _ = await Call(
                    runtime,
                    c,
                    EtsHeirHostNames.Setopts,
                    table,
                    Term.Tuple(Term.A(EtsHeirHostNames.Heir), Term.A(EtsHeirHostNames.None))
                );
                _ = await Call(
                    runtime,
                    c,
                    EtsHeirHostNames.Delete,
                    table
                );

                return true;
            });
            await owner.Process.Completion.WaitAsync(EtsHeirHostNames.Deadline);
        }
    }

    internal static async Task AtomicQueue()
    {
        await using var runtime = new ProcessRuntime(2);
        Register(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsHeirHostNames.Runtime,
            EtsHeirHostNames.ProcessFlag,
            Term.A(EtsHeirHostNames.Scheduler),
            Term.I(EtsHeirHostNames.OwnerLane)
        ));
        ProcessContext target = await receiver.Ready;
        _ = await receiver.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsHeirHostNames.Runtime,
            EtsHeirHostNames.ProcessFlag,
            Term.A(EtsHeirHostNames.Scheduler),
            Term.I(EtsHeirHostNames.ReceiverLane)
        ));
        Term table = await owner.InvokeAsync(async c => await Call(
            runtime,
            c,
            EtsHeirHostNames.New,
            Term.A(EtsHeirHostNames.Table),
            Term.List(Term.A(EtsHeirHostNames.Named), Term.A(EtsHeirHostNames.Public))
        ));
        object gate = typeof(ProcessRuntime).GetField(EtsHeirHostNames.Gate, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(runtime)!;
        PropertyInfo incoming = typeof(Mailbox).GetProperty(EtsHeirHostNames.Incoming, BindingFlags.Instance | BindingFlags.NonPublic)!;
        var original = (Action<Term>?)incoming.GetValue(target.Mailbox);
        int observations = 0;
        incoming.SetValue(
            target.Mailbox,
            (Action<Term>)(value =>
        {
            original?.Invoke(value);
            if (!Tag(value, EtsHeirHostNames.Transfer)) return;
            Require(!Monitor.IsEntered(gate));
            // Real native owner check while IncomingTerm is held proves ownership is not yet exposed.
            Task<bool> ownershipCheck;
            using (ExecutionContext.SuppressFlow())
                ownershipCheck = Task.Run(() => receiver.InvokeAsync(async current =>
            {
                try
                {
                    _ = await Call(
                        runtime,
                        current,
                        EtsHeirHostNames.Setopts,
                        table,
                        Nil.Value
                    );

                    return false;
                }
                catch (ErlangException error)
                {
                    return error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
                }
            }));
            bool oldOwner = ownershipCheck.GetAwaiter().GetResult();
            Require(oldOwner);
            Interlocked.Increment(ref observations);
        })
        );
        try
        {
            _ = await owner.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Give,
                table,
                receiver.Process.Pid,
                Gift()
            ));
            Require(observations == 1);
            await receiver.InvokeAsync(async c =>
            {
                _ = await Call(
                    runtime,
                    c,
                    EtsHeirHostNames.Setopts,
                    table,
                    Nil.Value
                );
                Require(await Receive(c, EtsHeirHostNames.Transfer, TimeSpan.Zero) is TupleTerm { Items.Count: 4 });
                _ = await Call(
                    runtime,
                    c,
                    EtsHeirHostNames.Delete,
                    table
                );

                return true;
            });
        }
        finally
        {
            incoming.SetValue(target.Mailbox, original);
        }
    }

    internal static async Task DeadHeir()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var doomed = new RuntimeNodeFoundationHostActor(runtime);
        await using var survivor = new RuntimeNodeFoundationHostActor(runtime);
        Term old = Term.A(EtsHeirHostNames.Table), next = Term.A(EtsHeirHostNames.Next);
        _ = await owner.InvokeAsync(async c => await Call(
            runtime,
            c,
            EtsHeirHostNames.New,
            next,
            Term.List(Term.A(EtsHeirHostNames.Named))
        ));
        _ = await owner.InvokeAsync(async c => await Call(
            runtime,
            c,
            EtsHeirHostNames.Setopts,
            next,
            Term.Tuple(Term.A(EtsHeirHostNames.Heir), doomed.Process.Pid, Gift())
        ));
        _ = await survivor.InvokeAsync(async c => await Call(
            runtime,
            c,
            EtsHeirHostNames.New,
            old,
            Term.List(Term.A(EtsHeirHostNames.Named))
        ));
        Term reference = await survivor.InvokeAsync(async c => await Call(
            runtime,
            c,
            EtsHeirHostNames.Whereis,
            old
        ));
        object gate = typeof(ProcessRuntime).GetField(EtsHeirHostNames.Gate, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(runtime)!;
        await survivor.Invoke(c =>
        {
            lock (gate)
            {
                runtime.Exit(c, doomed.Process.Pid, Term.A(EtsHeirHostNames.Kill));
                runtime.Exit(c, owner.Process.Pid, Term.A(EtsHeirHostNames.Kill));
                var rename = runtime.Modules.Call(
                    c,
                    EtsHeirHostNames.Ets,
                    EtsHeirHostNames.Rename,
                    reference,
                    next
                );
                Require(rename.IsCompletedSuccessfully && rename.GetAwaiter().GetResult().Equals(next));
            }

            return true;
        });
        await Task.WhenAll(owner.Process.Completion, doomed.Process.Completion).WaitAsync(EtsHeirHostNames.Deadline);
        Require((await survivor.InvokeAsync(async c => await Call(
            runtime,
            c,
            EtsHeirHostNames.Whereis,
            next
        ))).Equals(reference));
        _ = await survivor.InvokeAsync(async c => await Call(
            runtime,
            c,
            EtsHeirHostNames.Delete,
            reference
        ));
    }

    internal static async Task Options()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var borrower = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await owner.InvokeAsync(async c => await Call(
            runtime,
            c,
            EtsHeirHostNames.New,
            Term.A(EtsHeirHostNames.Table),
            Term.List(Term.A(EtsHeirHostNames.Named), Term.A(EtsHeirHostNames.Public))
        ));
        Term privateOption = Term.Tuple(Term.A(EtsHeirHostNames.Protection), Term.A(EtsHeirHostNames.Private));
        try
        {
            await BadArgument(() => owner.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Setopts,
                table,
                Term.List(privateOption, privateOption)
            )));
            _ = await borrower.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Insert,
                table,
                Term.Tuple(Term.I(EtsHeirHostNames.Key))
            ));
            await BadArgument(() => borrower.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Setopts,
                table,
                Nil.Value
            )));
            _ = await owner.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Setopts,
                table,
                privateOption
            ));
            await BadArgument(() => borrower.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Lookup,
                table,
                Term.I(EtsHeirHostNames.Key)
            )));
            _ = await owner.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Setopts,
                table,
                Term.Tuple(Term.A(EtsHeirHostNames.Heir), borrower.Process.Pid, Gift())
            ));
            _ = await owner.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Setopts,
                table,
                Term.Tuple(Term.A(EtsHeirHostNames.Heir), Term.A(EtsHeirHostNames.None))
            ));
        }
        finally
        {
            _ = await owner.InvokeAsync(async c => await Call(
                runtime,
                c,
                EtsHeirHostNames.Delete,
                table
            ));
        }
    }
}
