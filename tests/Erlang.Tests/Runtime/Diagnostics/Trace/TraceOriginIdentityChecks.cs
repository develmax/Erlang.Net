namespace Erlang.Tests;

internal static class TraceOriginIdentityChecks
{
    private static void Require(bool value) => TraceOriginIdentityAccess.Require(value);

    internal static async Task Identity()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapInternalTrace425.Register(runtime, registry));
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        ProcessContext own = await actor.Ready, alien = await other.Ready;
        Require(own.Self.Node == alien.Self.Node && own.Self.Creation == alien.Self.Creation && own.Self.Id == alien.Self.Id);
        Term flags = Term.List(Term.A(TraceOriginIdentityNames.Send));
        await TraceOriginIdentityAccess.Bad(
            actor,
            TraceOriginIdentityNames.Trace,
            alien.Self,
            Term.A(TraceOriginIdentityNames.True),
            flags
        );
        await TraceOriginIdentityAccess.Bad(
            actor,
            TraceOriginIdentityNames.Trace,
            own.Self,
            Term.A(TraceOriginIdentityNames.True),
            Term.List(Term.Tuple(Term.A(TraceOriginIdentityNames.Tracer), alien.Self), Term.A(TraceOriginIdentityNames.Send))
        );
        Term session = await TraceOriginIdentityAccess.Native(
            actor,
            TraceOriginIdentityNames.Create,
            Term.A(TraceOriginIdentityNames.Name),
            Term.A(TraceOriginIdentityNames.Undefined),
            Nil.Value
        );
        await TraceOriginIdentityAccess.Bad(
            actor,
            TraceOriginIdentityNames.Trace,
            session,
            alien.Self,
            Term.A(TraceOriginIdentityNames.True),
            flags
        );
        await TraceOriginIdentityAccess.Bad(
            actor,
            TraceOriginIdentityNames.Info,
            session,
            alien.Self,
            Term.A(TraceOriginIdentityNames.Flags)
        );
        Require((await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            TraceOriginIdentityNames.Runtime,
            TraceOriginIdentityNames.Info,
            own.Self,
            Term.A(TraceOriginIdentityNames.Flags)
        ))).Equals(
                Term.Tuple(Term.A(TraceOriginIdentityNames.Flags), Nil.Value)));
        // Genuine ETF creation mutation follows the differential regression's
        // external-PID path, rather than manufacturing a foreign local owner.
        byte[] encoded = ((BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            TraceOriginIdentityNames.Runtime,
            TraceOriginIdentityNames.Encode,
            own.Self
        ))).ToArray();
        encoded[^1] ^= 1;
        Term external = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            TraceOriginIdentityNames.Runtime,
            TraceOriginIdentityNames.Decode,
            new BitString(encoded)
        ));
        Require(external is Pid previous && previous.Node == own.Self.Node
            && previous.Id == own.Self.Id && previous.Creation != own.Self.Creation);
        foreach (Term key in new Term[] { Term.A(TraceOriginIdentityNames.Flags),
            Term.A(TraceOriginIdentityNames.Tracer), Term.A(TraceOriginIdentityNames.BadFlag), Term.I(0) })
        {
            Require((await actor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                TraceOriginIdentityNames.Runtime,
                TraceOriginIdentityNames.Info,
                external,
                key
            )))
                .Equals(Term.A(TraceOriginIdentityNames.Undefined)));
            Require((await TraceOriginIdentityAccess.Native(
                actor,
                TraceOriginIdentityNames.Info,
                session,
                external,
                key
            )).Equals(Term.A(TraceOriginIdentityNames.Undefined)));
        }
        await TraceOriginIdentityAccess.Bad(
            actor,
            TraceOriginIdentityNames.Info,
            session,
            own.Self,
            Term.I(0)
        );
        await TraceOriginIdentityAccess.Bad(
            actor,
            TraceOriginIdentityNames.Info,
            session,
            new Pid(TraceOriginIdentityNames.RemoteNode, own.Self.Id, own.Self.Creation),
            Term.A(TraceOriginIdentityNames.Flags)
        );
        await TraceOriginIdentityAccess.Native(actor, TraceOriginIdentityNames.Destroy, session);
        ProcessHandle dead = runtime.Spawn(_ => ValueTask.FromResult<Term>(Nil.Value));
        await dead.Completion;
        Term deadTracer = await TraceOriginIdentityAccess.Native(
            actor,
            TraceOriginIdentityNames.Create,
            Term.A(TraceOriginIdentityNames.Name),
            dead.Pid,
            Nil.Value
        );
        Require(deadTracer is TupleTerm { Items.Count: 2 });
        Require((await TraceOriginIdentityAccess.Native(actor, TraceOriginIdentityNames.Destroy, deadTracer))
            .Equals(Term.A(TraceOriginIdentityNames.True)));
        await TraceOriginIdentityAccess.Bad(
            actor,
            TraceOriginIdentityNames.Create,
            Term.A(TraceOriginIdentityNames.Name),
            alien.Self,
            Nil.Value
        );
    }

    internal static async Task Origin()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapInternalTrace425.Register(runtime, registry));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term[] trace = [Term.I(0), Term.A(TraceOriginIdentityNames.True), Term.List(Term.A(TraceOriginIdentityNames.BadFlag))];
        ErlangException native = await TraceOriginIdentityAccess.Bad(actor, TraceOriginIdentityNames.Trace, trace);
        TraceOriginIdentityAccess.Frame(
            native,
            TraceOriginIdentityNames.Module,
            TraceOriginIdentityNames.Trace,
            trace,
            TraceOriginIdentityNames.BadOption
        );
        Term[] pattern = [Term.A(TraceOriginIdentityNames.Send), Term.A(TraceOriginIdentityNames.True), Term.List(Term.A(TraceOriginIdentityNames.BadFlag))];
        TraceOriginIdentityAccess.Frame(
            await TraceOriginIdentityAccess.Bad(actor, TraceOriginIdentityNames.Pattern, pattern),
            TraceOriginIdentityNames.Module,
            TraceOriginIdentityNames.Pattern,
            pattern,
            TraceOriginIdentityNames.BadOption
        );
        Term[] invalidSession = [Term.I(0), Term.I(0), Term.A(TraceOriginIdentityNames.True), Nil.Value];
        TraceOriginIdentityAccess.Frame(
            await TraceOriginIdentityAccess.Bad(actor, TraceOriginIdentityNames.Trace, invalidSession),
            TraceOriginIdentityNames.Module,
            TraceOriginIdentityNames.Trace,
            invalidSession,
            TraceOriginIdentityNames.Session
        );
        bool old = false;
        try
        {
            await actor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                TraceOriginIdentityNames.Runtime,
                TraceOriginIdentityNames.Trace,
                trace
            ));
        }
        catch (ErlangException legacy)
        {
            TraceOriginIdentityAccess.Frame(
                legacy,
                TraceOriginIdentityNames.Runtime,
                TraceOriginIdentityNames.Trace,
                trace,
                TraceOriginIdentityNames.BadOption
            );
            old = true;
        }
        Require(old);
    }
}
