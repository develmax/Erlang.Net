using Erlang;
namespace Erlang.Tests;

internal static class CodePurgerHostAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(CodePurgerHostNames.Failure);
    }

    internal static object? Field(ProcessRuntime runtime, string name) => typeof(ProcessRuntime).GetField(name, CodePurgerHostNames.Flags)!.GetValue(runtime);

    internal static ErlangFunction Body(ProcessRuntime runtime)
    {
        object?[] args = [runtime, CodePurgerHostNames.Internal, CodePurgerHostNames.Native, 2, null];
        var type = typeof(ProcessRuntime).Assembly.GetType(CodePurgerHostNames.NativeType, true)!;
        Require((bool)type.GetMethod(CodePurgerHostNames.Capture, CodePurgerHostNames.Flags)!.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }

    internal static Task<Term> OnPurger(CodePurgerFixture fixture, string operation, string? module = null)
    {
        var context = (ProcessContext)Field(fixture.Runtime, CodePurgerHostNames.Actor)!;
        var scheduler = (TaskScheduler)typeof(ProcessContext).GetProperty(CodePurgerHostNames.Scheduler, CodePurgerHostNames.Flags)!.GetValue(context)!;
        var body = Body(fixture.Runtime);

        return Task.Factory.StartNew(
            async () => await body(context, [Term.A(module ?? CodePurgerHostNames.Subject), Term.A(operation)]),
            CancellationToken.None,
            TaskCreationOptions.DenyChildAttach,
            scheduler
        ).Unwrap();
    }

    internal static Task<Term> ActorTurn(ProcessContext context)
    {
        var scheduler = (TaskScheduler)typeof(ProcessContext).GetProperty(CodePurgerHostNames.Scheduler, CodePurgerHostNames.Flags)!.GetValue(context)!;

        return Task.Factory.StartNew<Term>(
            () => Term.A(CodePurgerHostNames.Ok),
            CancellationToken.None,
            TaskCreationOptions.DenyChildAttach,
            scheduler
        );
    }

    internal static ModuleCodeImage Code(PreparedBeamImage prepared)
    {
        object execution = typeof(PreparedBeamImage).GetProperty(CodePurgerHostNames.Execution, CodePurgerHostNames.Flags)!.GetValue(prepared)!;

        return (ModuleCodeImage)execution.GetType().GetProperty(CodePurgerHostNames.Image, CodePurgerHostNames.Flags)!.GetValue(execution)!;
    }

    internal static async Task<PreparedBeamImage> Publish(CodePurgerFixture fixture, string resource)
    {
        return await fixture.Actor.Invoke(context =>
        {
            var image = fixture.Runtime.Modules.PrepareBeam(CodePurgerOriginalAccess.Resource(resource), fixture.Dependencies);
            Require(fixture.Runtime.Modules.PublishPreparedBeam([image]).Status == BeamPublicationStatus.Published);

            return image;
        });
    }

    internal static void Empty(ProcessRuntime runtime, ModuleCodeImage old)
    {
        Require(Field(runtime, CodePurgerHostNames.Actor) is null && Field(runtime, CodePurgerHostNames.Source) is null
            && Field(runtime, CodePurgerHostNames.Session) is null && Field(runtime, CodePurgerHostNames.Operation) is null
            && ((Task)Field(runtime, CodePurgerHostNames.Retirement)!).IsCompletedSuccessfully
            && runtime.Modules.PendingPurge(old) is null);
    }

    internal static async Task<ReferenceTerm> Monitor(CodePurgerFixture fixture)
        => await fixture.Actor.Invoke(context => fixture.Runtime.Monitor(context, fixture.Purger.Pid));

    internal static async Task Down(CodePurgerFixture fixture, ReferenceTerm reference)
    {
        await fixture.Actor.InvokeAsync(async context =>
        {
            Term? value = await context.Mailbox.ReceiveAsync<Term>(
                message => message is TupleTerm { Items.Count: 5 } tuple
                && tuple.Items[0].Equals(Term.A(CodePurgerHostNames.Down)) && tuple.Items[1].Equals(reference) ? message : null,
                CodePurgerHostNames.Deadline,
                context.Cancellation
            );
            Require(value is not null);

            return true;
        });
    }
}
