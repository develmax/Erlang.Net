using Erlang;
namespace Erlang.Tests;

internal static class CodePurgerHostChecks
{
    internal static async Task RoleAndWindow()
    {
        await using var fixture = await CodePurgerFixture.Create();
        var body = CodePurgerHostAccess.Body(fixture.Runtime);
        await fixture.Actor.InvokeAsync(async context =>
        {
            bool refused = false;
            try
            {
                await body(context, [Term.I(17), Nil.Value]);
            }
            catch (ErlangException error)
            {
                refused = error.Reason.Equals(Term.A(CodePurgerHostNames.NotSupported));
            }
            CodePurgerHostAccess.Require(refused);
            Term old = await fixture.Runtime.Modules.Call(
                context,
                CodePurgerHostNames.ErLang,
                CodePurgerHostNames.SystemInfo,
                Term.A(CodePurgerHostNames.Outstanding)
            );
            CodePurgerHostAccess.Require(old.Equals(Term.I(2 * CodePurgerHostNames.Schedulers)));
            Term exchanged = await fixture.Runtime.Modules.Call(
                context,
                CodePurgerHostNames.ErLang,
                CodePurgerHostNames.SystemFlag,
                Term.A(CodePurgerHostNames.Outstanding),
                Term.I(1)
            );
            CodePurgerHostAccess.Require(exchanged.Equals(old));
            Term current = await fixture.Runtime.Modules.Call(
                context,
                CodePurgerHostNames.ErLang,
                CodePurgerHostNames.SystemInfo,
                Term.A(CodePurgerHostNames.Outstanding)
            );
            CodePurgerHostAccess.Require(current.Equals(Term.I(1)));
            bool bad = false;
            try
            {
                await fixture.Runtime.Modules.Call(
                    context,
                    CodePurgerHostNames.ErLang,
                    CodePurgerHostNames.SystemFlag,
                    Term.A(CodePurgerHostNames.Outstanding),
                    Term.I(0)
                );
            }
            catch (ErlangException error)
            {
                bad = error.Reason.Equals(Term.A(CodePurgerHostNames.BadArgument));
            }
            CodePurgerHostAccess.Require(bad);

            return true;
        });
        bool badOperation = false;
        try
        {
            await CodePurgerHostAccess.OnPurger(fixture, CodePurgerOriginalNames.Invalid);
        }
        catch (ErlangException error)
        {
            badOperation = error.Reason.Equals(Term.A(CodePurgerHostNames.BadArgument));
        }
        CodePurgerHostAccess.Require(badOperation);
        await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.FirstBeam);
        await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.SecondBeam);
        Term sourceResult = await fixture.Actor.InvokeAsync(async context => await fixture.Runtime.Modules.Call(
            context,
            CodePurgerHostNames.Module,
            CodePurgerHostNames.SoftPurge,
            Term.A(CodePurgerHostNames.Subject)
        ));
        CodePurgerHostAccess.Require(sourceResult.Equals(Term.A(CodePurgerHostNames.True)));

        await using var altered = new ProcessRuntime(1);
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            altered,
            (registry, scope) =>
        {
            byte[] raw = CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.PurgerBeam);
            byte[] changed = BeamMetadataModeledBytes.WithAttributes(raw, Cons.From([Term.Tuple(Term.A(CodePurgerHostNames.AlteredAuthority), Cons.From([Term.I(1)]))]));
            var image = scope.Prepare(() => registry.PrepareBeam(changed, fixture.Dependencies));

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                CodePurgerHostAccess.Require(registry.PublishPreparedBeam([image]).Status == BeamPublicationStatus.Published);
            });
        }
        );
        await using var parent = new RuntimeNodeFoundationHostActor(altered);
        await parent.Invoke(context =>
        {
            object?[] args = [context, CodePurgerHostNames.Module, CodePurgerHostNames.Start, Array.Empty<Term>(), null];
            bool started = (bool)typeof(ProcessRuntime).GetMethod(CodePurgerHostNames.Spawn, CodePurgerHostNames.Flags)!.Invoke(altered, args)!;
            CodePurgerHostAccess.Require(!started && args[4] is null && CodePurgerHostAccess.Field(altered, CodePurgerHostNames.Actor) is null);

            return true;
        });
    }

    internal static async Task PrepareAbortFence()
    {
        await using var fixture = await CodePurgerFixture.Create();
        PreparedBeamImage first = await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.FirstBeam);
        Term fun = await fixture.Actor.InvokeAsync(async context => await fixture.Runtime.Modules.Call(context, CodePurgerHostNames.Subject, CodePurgerHostNames.FunValue));
        await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.SecondBeam);
        ModuleCodeImage old = CodePurgerHostAccess.Code(first);
        CodePurgerHostAccess.Require((await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Prepare)).Equals(Term.A(CodePurgerHostNames.True)));
        Task pending = fixture.Runtime.Modules.PendingPurge(old)
            ?? throw new InvalidOperationException(CodePurgerHostNames.Failure);
        CodePurgerHostAccess.Require(!pending.IsCompleted);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Term> applying = fixture.Actor.InvokeAsync(async context =>
        {
            entered.TrySetResult();

            return await fixture.Runtime.Modules.Call(
                context,
                CodePurgerHostNames.ErLang,
                CodePurgerHostNames.Apply,
                fun,
                Nil.Value
            );
        });
        await entered.Task.WaitAsync(CodePurgerHostNames.Deadline);
        await CodePurgerHostAccess.ActorTurn(await fixture.Actor.Ready).WaitAsync(CodePurgerHostNames.Deadline);
        CodePurgerHostAccess.Require(!applying.IsCompleted && !pending.IsCompleted);
        CodePurgerHostAccess.Require((await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Abort)).Equals(Term.A(CodePurgerHostNames.False)));
        CodePurgerHostAccess.Require((await applying.WaitAsync(CodePurgerHostNames.Deadline)).Equals(Term.I(1)) && pending.IsCompletedSuccessfully && fixture.Runtime.Modules.PendingPurge(old) is null);
        CodePurgerHostAccess.Require((await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Prepare)).Equals(Term.A(CodePurgerHostNames.True)));
        CodePurgerHostAccess.Require((await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Complete)).Equals(Term.A(CodePurgerHostNames.True)) && !fixture.Runtime.Modules.HasOldCode(CodePurgerHostNames.Subject));
    }

    internal static async Task OnLoadSavedOld()
    {
        await using var fixture = await CodePurgerFixture.Create();
        PreparedBeamImage first = await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.FirstBeam);
        Term savedFun = await fixture.Actor.InvokeAsync(async context => await fixture.Runtime.Modules.Call(context, CodePurgerHostNames.Subject, CodePurgerHostNames.FunValue));
        await fixture.Actor.Invoke(context => fixture.Runtime.Modules.DeleteModule(CodePurgerHostNames.Subject));
        PreparedBeamImage rejected = fixture.Runtime.Modules.PrepareBeam(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.RejectedBeam), fixture.Dependencies);
        typeof(ModuleRegistry).GetMethod(CodePurgerHostNames.Stage, CodePurgerHostNames.Flags)!.Invoke(fixture.Runtime.Modules, [rejected]);
        Term result = await fixture.Actor.InvokeAsync(async context => await fixture.Runtime.Modules.InvokeLoaderOnLoad(context, Term.A(CodePurgerHostNames.Subject)));
        CodePurgerHostAccess.Require(result.Equals(Term.A(CodePurgerHostNames.Rejected)));
        typeof(ModuleRegistry).GetMethod(CodePurgerHostNames.Finish, CodePurgerHostNames.Flags)!.Invoke(fixture.Runtime.Modules, [CodePurgerHostNames.Subject, false]);
        CodePurgerHostAccess.Require((await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.PrepareOnLoad)).Equals(Term.A(CodePurgerHostNames.True)));
        ModuleCodeImage candidate = CodePurgerHostAccess.Code(rejected), old = CodePurgerHostAccess.Code(first);
        CodePurgerHostAccess.Require(fixture.Runtime.Modules.PendingPurge(candidate) is not null && fixture.Runtime.Modules.PendingPurge(old) is null);
        await fixture.Actor.InvokeAsync(async context =>
        {
            Term wire = await fixture.Runtime.Modules.Call(
                context,
                CodePurgerHostNames.ErLang,
                CodePurgerHostNames.Encode,
                savedFun
            );
            Term restored = await fixture.Runtime.Modules.Call(
                context,
                CodePurgerHostNames.ErLang,
                CodePurgerHostNames.Decode,
                wire
            );
            Term value = await fixture.Runtime.Modules.Call(
                context,
                CodePurgerHostNames.ErLang,
                CodePurgerHostNames.Apply,
                restored,
                Nil.Value
            );
            CodePurgerHostAccess.Require(restored.Equals(savedFun) && value.Equals(Term.I(1)));

            return true;
        });
        CodePurgerHostAccess.Require((await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Complete)).Equals(Term.A(CodePurgerHostNames.True)));
        CodePurgerHostAccess.Require(fixture.Runtime.Modules.HasOldCode(CodePurgerHostNames.Subject) && fixture.Runtime.Modules.PendingPurge(candidate) is null);
        await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Prepare);
        CodePurgerHostAccess.Require(fixture.Runtime.Modules.PendingPurge(old) is not null);
        await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Complete);
        CodePurgerHostAccess.Require(!fixture.Runtime.Modules.HasOldCode(CodePurgerHostNames.Subject));
    }

    internal static async Task OwnerDeath()
    {
        await using var fixture = await CodePurgerFixture.Create();
        PreparedBeamImage first = await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.FirstBeam);
        await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.SecondBeam);
        ModuleCodeImage old = CodePurgerHostAccess.Code(first);
        ReferenceTerm reference = await CodePurgerHostAccess.Monitor(fixture);
        await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Prepare);
        CodePurgerHostAccess.Require(fixture.Runtime.Modules.PendingPurge(old) is not null);
        await fixture.Actor.Invoke(context =>
{
    fixture.Runtime.Exit(context, fixture.Purger.Pid, Term.A(CodePurgerHostNames.Kill));

    return true;
});
        await CodePurgerHostAccess.Down(fixture, reference);
        CodePurgerHostAccess.Empty(fixture.Runtime, old);
        CodePurgerHostAccess.Require(fixture.Runtime.Modules.HasOldCode(CodePurgerHostNames.Subject));
    }

    internal static async Task Shutdown()
    {
        for (int mode = 0; mode < 3; mode++)
        {
            await using var fixture = await CodePurgerFixture.Create();
            PreparedBeamImage first = await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.FirstBeam);
            await CodePurgerHostAccess.Publish(fixture, CodePurgerOriginalNames.SecondBeam);
            ModuleCodeImage old = CodePurgerHostAccess.Code(first);
            await CodePurgerHostAccess.OnPurger(fixture, CodePurgerHostNames.Prepare);
            Task pending = fixture.Runtime.Modules.PendingPurge(old)!;
            if (mode == 0) await fixture.Runtime.DisposeAsync();
            else if (mode == 1)
            {
                await fixture.Runtime.RequestHalt(0, new(false));
                await fixture.Runtime.HaltQuiescence.WaitAsync(CodePurgerHostNames.Deadline);
            }
            else
            {
                await fixture.Actor.Invoke(context =>
{
    fixture.Runtime.Exit(context, fixture.Runtime.InitializationPid, Term.A(CodePurgerHostNames.Kill));

    return true;
});
                await fixture.Runtime.DisposeAsync();
            }
            CodePurgerHostAccess.Require(pending.IsCompletedSuccessfully);
            CodePurgerHostAccess.Empty(fixture.Runtime, old);
        }
    }
}
