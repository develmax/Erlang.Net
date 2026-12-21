namespace Erlang.Tests;

internal static class DebugInternalChecks
{
    internal static async Task Source()
    {
        await using var runtime = new ProcessRuntime();
        await DebugInternalAccess.Initialize(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await runtime.Modules.Call(
                context,
                DebugInternalTestNames.Runtime,
                DebugInternalTestNames.Flag,
                Term.A(DebugInternalTestNames.Logger),
                Term.A(DebugInternalTestNames.Undefined)
            );
            await DebugInternalAccess.Error(context, Term.A(DebugInternalTestNames.Reds), ErlangErrorReasons.UndefinedFunction);
            DebugInternalAccess.Require((await DebugInternalAccess.Enabled(context, true)).Equals(Term.A(ErlangBooleanAtoms.False)));
            DebugInternalAccess.Require((await DebugInternalAccess.Enabled(context, true)).Equals(Term.A(ErlangBooleanAtoms.True)));
            DebugInternalAccess.Require((await DebugInternalAccess.Get(context, Term.A(DebugInternalTestNames.Available))).Equals(Term.A(ErlangBooleanAtoms.True)));
            await DebugInternalAccess.Error(context, Term.A(DebugInternalTestNames.Unknown), ErlangErrorReasons.BadArgument);
            bool capability = false;
            try
            {
                await DebugInternalAccess.Get(context, Term.A(DebugInternalTestNames.Memory));
            }
            catch (NotSupportedException)
            {
                capability = true;
            }
            DebugInternalAccess.Require(capability);
            DebugInternalAccess.Require((await DebugInternalAccess.Enabled(context, false)).Equals(Term.A(ErlangBooleanAtoms.True)));
            await DebugInternalAccess.Error(context, Nil.Value, ErlangErrorReasons.UndefinedFunction);

            return true;
        });
    }

    internal static async Task Owner()
    {
        var runtime = new ProcessRuntime();
        await using var foreign = new ProcessRuntime();
        await DebugInternalAccess.Initialize(runtime);
        await foreign.InitializeModulesAsync(_ => { });
        ErlangFunction body = DebugInternalAccess.Capture(runtime, DebugInternalTestNames.Set, 2);
        ProcessContext? saved = null;
        try
        {
            await using (var actor = new RuntimeNodeFoundationHostActor(foreign))
                await actor.InvokeAsync(async context =>
            {
                bool rejected = false;
                try
                {
                    await body(context, [Term.A(DebugInternalTestNames.Available), Term.A(ErlangBooleanAtoms.True)]);
                }
                catch (ArgumentException)
                {
                    rejected = true;
                }
                DebugInternalAccess.Require(rejected);

                return true;
            });
            await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
                await actor.InvokeAsync(async context =>
            {
                saved = context;
                DebugLocksAccess.Cancel(context);
                bool rejected = false;
                try
                {
                    await body(context, [Term.A(DebugInternalTestNames.Available), Term.A(ErlangBooleanAtoms.True)]);
                }
                catch (OperationCanceledException)
                {
                    rejected = true;
                }
                DebugInternalAccess.Require(rejected);

                return true;
            });
            await using (var keeper = new RuntimeNodeFoundationHostActor(runtime))
                await keeper.InvokeAsync(async context =>
            {
                await DebugInternalAccess.Error(context, Term.A(DebugInternalTestNames.Available), ErlangErrorReasons.UndefinedFunction);

                return true;
            });
            await runtime.DisposeAsync();
            bool closed = false;
            try
            {
                await body(saved!, [Term.A(DebugInternalTestNames.Available), Term.A(ErlangBooleanAtoms.True)]);
            }
            catch (ObjectDisposedException)
            {
                closed = true;
            }
            DebugInternalAccess.Require(closed);
        }
        finally
        {
            await runtime.DisposeAsync();
        }
    }

    internal static async Task Warning()
    {
        foreach (var mode in new[] { RuntimeWarningMapping.Warning, RuntimeWarningMapping.Info, RuntimeWarningMapping.Error })
        {
            await using var runtime = new ProcessRuntime(
                DebugInternalTestNames.DefaultNode,
                null,
                64,
                null,
                1,
                new ProcessRuntimeOptions(mode)
            );
            await DebugInternalAccess.Initialize(runtime);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                await runtime.Modules.Call(
                    context,
                    DebugInternalTestNames.Runtime,
                    DebugInternalTestNames.Flag,
                    Term.A(DebugInternalTestNames.Logger),
                    context.Self
                );
                Term pid = await runtime.Modules.Call(
                    context,
                    DebugInternalTestNames.Runtime,
                    DebugInternalTestNames.PidToList,
                    context.Self
                );
                string pidText = string.Concat(Cons.Items(pid).Cast<Integer>().Select(i => (char)(int)i.Value));
                Term groupLeader = await runtime.Modules.Call(context, DebugInternalTestNames.Runtime, DebugInternalTestNames.GroupLeader);
                Term expectedArguments = Term.List(Term.String(DebugInternalTestNames.ProcessPrefix + pidText + DebugInternalTestNames.Space + DebugInternalTestNames.Message));
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Integer before = (Integer)await runtime.Modules.Call(
                        context,
                        DebugInternalTestNames.Runtime,
                        DebugInternalTestNames.SystemTime,
                        Term.A(DebugInternalTestNames.Microsecond)
                    );
                    await DebugInternalAccess.Enabled(context, true);
                    Term? notice = await context.ReceiveAsync(message => message, DebugInternalTestNames.Deadline);
                    Integer after = (Integer)await runtime.Modules.Call(
                        context,
                        DebugInternalTestNames.Runtime,
                        DebugInternalTestNames.SystemTime,
                        Term.A(DebugInternalTestNames.Microsecond)
                    );
                    DebugInternalAccess.Require(notice is TupleTerm { Items.Count: 5 });
                    var tuple = (TupleTerm)notice!;
                    string level = mode == RuntimeWarningMapping.Warning ? DebugInternalTestNames.Warning : mode == RuntimeWarningMapping.Info ? DebugInternalTestNames.Info : DebugInternalTestNames.Error;
                    string tag = mode == RuntimeWarningMapping.Warning ? DebugInternalTestNames.WarningMessage : mode == RuntimeWarningMapping.Info ? DebugInternalTestNames.InfoMessage : DebugInternalTestNames.Error;
                    DebugInternalAccess.Require(tuple.Items[0].Equals(Term.A(DebugInternalTestNames.Log)) && tuple.Items[1].Equals(Term.A(level)) && tuple.Items[2].Equals(Term.String(DebugInternalTestNames.Format)) && tuple.Items[3].Equals(expectedArguments) && tuple.Items[4] is MapTerm { Entries.Count: 4 });
                    var metadata = (MapTerm)tuple.Items[4];
                    DebugInternalAccess.Require(metadata.Get(Term.A(DebugInternalTestNames.Pid)).Equals(context.Self) && metadata.Get(Term.A(DebugInternalTestNames.Gl)).Equals(groupLeader));
                    var origin = metadata.Get(Term.A(DebugInternalTestNames.ErrorLogger)) as MapTerm;
                    DebugInternalAccess.Require(origin is { Entries.Count: 2 } && origin.Get(Term.A(DebugInternalTestNames.Emulator)).Equals(Term.A(ErlangBooleanAtoms.True)) && origin.Get(Term.A(DebugInternalTestNames.Tag)).Equals(Term.A(tag)));
                    var time = metadata.Get(Term.A(DebugInternalTestNames.Time)) as Integer;
                    DebugInternalAccess.Require(time is not null && time.Value >= before.Value && time.Value <= after.Value);
                }

                return true;
            });
        }
    }
}
