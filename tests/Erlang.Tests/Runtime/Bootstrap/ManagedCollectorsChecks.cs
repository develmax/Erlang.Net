namespace Erlang.Tests;

internal static class ManagedCollectorsChecks
{
    internal static async Task Authority()
    {
        await using var runtime = new ProcessRuntime();
        await using var foreign = new ProcessRuntime();
        await ManagedCollectorsAccess.Initialize(runtime);
        await foreign.InitializeModulesAsync(_ => { });
        ErlangFunction check = ManagedCollectorsAccess.Capture(
            runtime,
            ManagedCollectorsNames.Trace,
            ManagedCollectorsNames.Check,
            0
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            ManagedCollectorsAccess.Require((await check(context, [])).Equals(Term.A(ErlangBooleanAtoms.False)));
            foreach (var item in new[]
            {
                (ManagedCollectorsNames.Literal, ManagedCollectorsNames.Release, 0),
                (ManagedCollectorsNames.Literal, ManagedCollectorsNames.Copy, 3),
                (ManagedCollectorsNames.Trace, ManagedCollectorsNames.Clean, 1)
            })
            {
                ErlangFunction body = ManagedCollectorsAccess.Capture(
                    runtime,
                    item.Item1,
                    item.Item2,
                    item.Item3
                );
                bool refused = false;
                try
                {
                    _ = await body(context, Enumerable.Repeat<Term>(Nil.Value, item.Item3).ToArray());
                }
                catch (ErlangException error)
                {
                    refused = error.Reason.Equals(Term.A(ManagedCollectorsNames.NotSupported));
                }
                ManagedCollectorsAccess.Require(refused);
                ManagedCollectorsAccess.Require(runtime.Modules.SourceOwner(item.Item1, item.Item2, item.Item3) is PreparedBeamImage);
            }

            return true;
        });
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        await other.InvokeAsync(async context =>
        {
            bool refused = false;
            try
            {
                _ = await check(context, []);
            }
            catch (ArgumentException)
            {
                refused = true;
            }
            ManagedCollectorsAccess.Require(refused);

            return true;
        });
        await actor.InvokeAsync(async context =>
        {
            ManagedCollectorsAccess.Cancel(context);
            bool refused = false;
            try
            {
                _ = await check(context, []);
            }
            catch (OperationCanceledException)
            {
                refused = true;
            }
            ManagedCollectorsAccess.Require(refused);

            return true;
        });
    }

    internal static async Task Protocol()
    {
        await using var runtime = new ProcessRuntime();
        await ManagedCollectorsAccess.Initialize(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext parent = await owner.Ready;
        ProcessHandle literalHandle = ManagedCollectorsAccess.Spawn(runtime, parent, ManagedCollectorsNames.Literal);
        ProcessHandle traceHandle = ManagedCollectorsAccess.Spawn(runtime, parent, ManagedCollectorsNames.Trace);
        ProcessContext literal = await ManagedCollectorsAccess.Role(runtime, ManagedCollectorsNames.LiteralSlot);
        ProcessContext trace = await ManagedCollectorsAccess.Role(runtime, ManagedCollectorsNames.TraceSlot);
        await owner.InvokeAsync(async context =>
        {
            _ = await runtime.Modules.Call(
                context,
                ManagedCollectorsNames.Erlang,
                ManagedCollectorsNames.Suspend,
                literalHandle.Pid
            );
            _ = await runtime.Modules.Call(
                context,
                ManagedCollectorsNames.Erlang,
                ManagedCollectorsNames.Suspend,
                traceHandle.Pid
            );

            return true;
        });
        ManagedCollectorsAccess.Require(!literalHandle.Completion.IsCompleted && !traceHandle.Completion.IsCompleted);
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext recipient = await target.Ready;
        Term area = Term.Tuple(Term.A(ManagedCollectorsNames.Area), Term.List(Term.I(31), Term.Tuple(Term.I(7))));
        ErlangFunction copy = ManagedCollectorsAccess.Capture(
            runtime,
            ManagedCollectorsNames.Literal,
            ManagedCollectorsNames.Copy,
            3
        );
        ErlangFunction clean = ManagedCollectorsAccess.Capture(
            runtime,
            ManagedCollectorsNames.Trace,
            ManagedCollectorsNames.Clean,
            1
        );
        runtime.Send(recipient.Self, Term.A(ManagedCollectorsNames.Before));
        ManagedCollectorsAccess.Require((await copy(literal, [recipient.Self, area, Term.A(ManagedCollectorsNames.Init)])).Equals(Term.A(ManagedCollectorsNames.Ok)));
        ManagedCollectorsAccess.Require((await clean(trace, [recipient.Self])).Equals(Term.A(ErlangBooleanAtoms.True)));
        runtime.Send(recipient.Self, Term.A(ManagedCollectorsNames.After));
        ManagedCollectorsAccess.Require(ManagedCollectorsAccess.Requests(runtime).Length == 2);
        ManagedCollectorsAccess.Require(ManagedCollectorsAccess.Snapshot(literal).Count == 0
            && ManagedCollectorsAccess.Snapshot(trace).Count == 0);
        await target.InvokeAsync(async context =>
        {
            Term? first = await context.ReceiveAsync(message => message);
            Term? second = await context.ReceiveAsync(message => message);
            ManagedCollectorsAccess.Require(Term.A(ManagedCollectorsNames.Before).Equals(first)
                && Term.A(ManagedCollectorsNames.After).Equals(second));

            return true;
        });
        ManagedCollectorsAccess.Require(ManagedCollectorsAccess.Requests(runtime).Length == 0);
        Term expected = Term.Tuple(
            Term.A(ManagedCollectorsNames.CopyLiterals),
            Term.Tuple(area, Term.A(ManagedCollectorsNames.Init), recipient.Self),
            Term.A(ManagedCollectorsNames.Ok)
        );
        ManagedCollectorsAccess.Require(ManagedCollectorsAccess.Snapshot(literal).SequenceEqual([expected]));
        ManagedCollectorsAccess.Require(ManagedCollectorsAccess.Snapshot(trace).SequenceEqual<Term>([recipient.Self]));
    }

    internal static async Task Shutdown()
    {
        var runtime = new ProcessRuntime();
        try
        {
            await ManagedCollectorsAccess.Initialize(runtime);
            var owner = new RuntimeNodeFoundationHostActor(runtime);
            ProcessContext parent = await owner.Ready;
            ProcessHandle literalHandle = ManagedCollectorsAccess.Spawn(runtime, parent, ManagedCollectorsNames.Literal);
            ProcessContext literal = await ManagedCollectorsAccess.Role(runtime, ManagedCollectorsNames.LiteralSlot);
            var target = new RuntimeNodeFoundationHostActor(runtime);
            ProcessContext recipient = await target.Ready;
            await owner.InvokeAsync(async context =>
            {
                _ = await runtime.Modules.Call(
                    context,
                    ManagedCollectorsNames.Erlang,
                    ManagedCollectorsNames.Suspend,
                    literalHandle.Pid
                );

                return true;
            });
            ErlangFunction copy = ManagedCollectorsAccess.Capture(
                runtime,
                ManagedCollectorsNames.Literal,
                ManagedCollectorsNames.Copy,
                3
            );
            _ = await copy(literal, [recipient.Self, Term.Tuple(Term.I(43)), Term.A(ManagedCollectorsNames.Init)]);
            object request = ManagedCollectorsAccess.Requests(runtime).Single();
            object slot = ManagedCollectorsAccess.Field(runtime, ManagedCollectorsNames.LiteralSlot)!;
            await runtime.DisposeAsync();
            ManagedCollectorsAccess.Require(literalHandle.Completion.IsCompleted && target.Process.Completion.IsCompleted
                && owner.Process.Completion.IsCompleted && ManagedCollectorsAccess.Requests(runtime).Length == 0);
            foreach (string field in new[] { ManagedCollectorsNames.Requester, ManagedCollectorsNames.Target, ManagedCollectorsNames.Reply })
                ManagedCollectorsAccess.Require(ManagedCollectorsAccess.Property(request, field) is null);
            ManagedCollectorsAccess.Require(ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Actor) is null
                && ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Source) is null);
            await target.DisposeAsync();
            await owner.DisposeAsync();
        }
        finally
        {
            await runtime.DisposeAsync();
        }
    }
}
