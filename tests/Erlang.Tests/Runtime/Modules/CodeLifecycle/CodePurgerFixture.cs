using Erlang;
namespace Erlang.Tests;

internal sealed class CodePurgerFixture : IAsyncDisposable
{
    internal ProcessRuntime Runtime { get; }

    private CodePurgerFixture(bool owned)
    {
        Runtime = owned ? OwnedGuestRuntimeFactory.Create() : new(CodePurgerHostNames.Schedulers);
    }

    internal RuntimeNodeFoundationHostActor Actor { get; private set; } = null!;
    internal ProcessHandle Purger { get; private set; } = null!;
    internal BeamDependencySelection Dependencies { get; } = new([CodePurgerHostNames.ErLang, CodePurgerHostNames.Internal, CodePurgerHostNames.Module, CodePurgerHostNames.Subject, CodePurgerOriginalNames.Module, CodePurgerOriginalNames.File]);

    internal static async Task<CodePurgerFixture> Create(bool owned = false)
    {
        var fixture = new CodePurgerFixture(owned);
        try
        {
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                fixture.Runtime,
                (registry, scope) =>
            {
                var facet = scope.Prepare(() => registry.PrepareBeam(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.FacetBeam), fixture.Dependencies));
                var purger = scope.Prepare(() => registry.PrepareBeam(CodePurgerOriginalAccess.Resource(CodePurgerOriginalNames.PurgerBeam), fixture.Dependencies));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    CodePurgerHostAccess.Require(registry.PublishPreparedBeam([facet, purger]).Status == BeamPublicationStatus.Published);
                });
            }
            );
            fixture.Actor = new(fixture.Runtime);
            fixture.Purger = await fixture.Actor.Invoke(context =>
            {
                object?[] args = [context, CodePurgerHostNames.Module, CodePurgerHostNames.Start, Array.Empty<Term>(), null];
                bool started = (bool)typeof(ProcessRuntime).GetMethod(CodePurgerHostNames.Spawn, CodePurgerHostNames.Flags)!.Invoke(fixture.Runtime, args)!;
                CodePurgerHostAccess.Require(started);

                return (ProcessHandle)args[4]!;
            });
            long start = Environment.TickCount64;
            while (!fixture.Runtime.WhereIs(CodePurgerHostNames.Module).Equals(fixture.Purger.Pid)
                && Environment.TickCount64 - start < CodePurgerHostNames.Deadline.TotalMilliseconds) await Task.Delay(1);
            CodePurgerHostAccess.Require(fixture.Runtime.WhereIs(CodePurgerHostNames.Module).Equals(fixture.Purger.Pid));

            return fixture;
        }
        catch (Exception error)
        {
            try
            {
                await fixture.DisposeAsync();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(error, cleanup);
            }
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Close actual runtime/session owners first; a blocked source admission
        // must not keep the host command reader from reaching its channel end.
        Exception? failure = null;
        try
        {
            await Runtime.DisposeAsync();
        }
        catch (Exception error)
        {
            failure = error;
        }
        if (Actor is not null)
            try
            {
                await Actor.DisposeAsync();
            }
            catch (Exception error)
            {
                if (failure is not null) throw new AggregateException(failure, error);
                throw;
            }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
