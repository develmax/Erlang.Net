using Erlang;
namespace Erlang.Tests;

internal static class CountersHostAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(CountersHostNames.Failure);
    }

    internal static async Task<ProcessRuntime> Create()
    {
        var runtime = new ProcessRuntime(CountersHostNames.Lanes);
        try
        {
            using var facet = CountersOriginalPreparation.Prepare(runtime, runtime.Modules);
            await runtime.InitializeModulesAsync(registry =>
            {
                Require(registry.PublishPreparedBeam(facet).Status == BeamPublicationStatus.Published);
                CountersOriginalPreparation.AssertPublished(registry, facet);
            });

            return runtime;
        }
        catch
        {
            await runtime.DisposeAsync();
            throw;
        }
    }

    internal static Task<Term> Call(
        RuntimeNodeFoundationHostActor actor,
        ProcessRuntime runtime,
        string function,
        params Term[] arguments
    )
        => actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            CountersHostNames.Internal,
            function,
            arguments
        ));

    internal static async Task BadArgument(
        RuntimeNodeFoundationHostActor actor,
        ProcessRuntime runtime,
        string function,
        params Term[] arguments
    )
    {
        bool refused = false;
        try
        {
            _ = await Call(
                actor,
                runtime,
                function,
                arguments
            );
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            refused = true;
        }
        Require(refused);
    }

    internal static IDisposable Hold(ProcessRuntime runtime, Term reference, bool invocation)
    {
        if (invocation)
        {
            object owner = typeof(ProcessRuntime).GetField(CountersHostNames.Owner, CountersHostNames.Members)!.GetValue(runtime)!;

            return (IDisposable)owner.GetType().GetMethod(CountersHostNames.Enter, CountersHostNames.Members)!.Invoke(owner, null)!;
        }
        object entry = typeof(ResourceReferenceTerm).GetProperty(CountersHostNames.Entry, CountersHostNames.Members)!.GetValue(reference)!;
        Type rootType = typeof(ProcessRuntime).Assembly.GetType(CountersHostNames.RootType)!;
        object root = entry.GetType().GetMethod(CountersHostNames.Read, CountersHostNames.Members)!.MakeGenericMethod(rootType).Invoke(entry, null)!;
        object array = rootType.GetProperty(CountersHostNames.Array, CountersHostNames.Members)!.GetValue(root)!;

        return (IDisposable)array.GetType().GetMethod(CountersHostNames.Acquire, CountersHostNames.Members)!.Invoke(array, null)!;
    }
}
