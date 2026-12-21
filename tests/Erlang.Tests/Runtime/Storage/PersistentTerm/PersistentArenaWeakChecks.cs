using System.Runtime.CompilerServices;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class PersistentArenaWeakChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(1);
        new Parser(GuestStoredFunctionNames.Source).ParseModule().Register(runtime.Modules);
        object store = PersistentArenaHostAccess.Create(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        try
        {
            var weak = await actor.InvokeAsync(context => Stage(store, context));
            _ = await actor.Invoke(_ => true);
            GuestStoredFunctionAccess.Collected(weak.Graph);
            GuestStoredFunctionAccess.Collected(weak.BinaryWrapper);
            GuestStoredFunctionAccess.Collected(weak.Function);
            await actor.InvokeAsync(async context =>
            {
                var value = (TupleTerm)PersistentArenaHostAccess.Get(store, context, Term.A(PersistentArenaHostNames.Key));
                var graph = (TupleTerm)value.Items[0];
                var function = (FunctionTerm)value.Items[1];
                PersistentArenaHostAccess.Require(ReferenceEquals(graph.Items[0], graph.Items[1])
                    && ((BitString)((TupleTerm)graph.Items[0]).Items[0]).BitLength == 1001
                    && ReferenceEquals(function.Environment.Single(), graph));
                var returned = (TupleTerm)await function.Invoke(context, [Nil.Value]);
                // Public invocation exports a detached copy_struct result.
                // The actual stored DAG identity was checked above, before it.
                PersistentArenaHostAccess.Require(returned.Items[0].Equals(graph)
                    && !ReferenceEquals(returned.Items[0], graph) && returned.Items[1] is Nil);

                return true;
            });
        }
        finally
        {
            await PersistentArenaHostAccess.Close(store);
        }
        PersistentArenaHostAccess.Empty(store);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference<object> Graph, WeakReference<object> BinaryWrapper, WeakReference<object> Function)> Stage(object store, ProcessContext context)
    {
        var binary = new BitString(Enumerable.Range(0, 2048).Select(index => (byte)index).ToArray()).SliceBits(5, 1001);
        var shared = Term.Tuple(binary, Term.List(Term.I(1), Term.I(2)));
        var graph = Term.Tuple(shared, shared);
        var function = (FunctionTerm)await context.Runtime.Modules.Call(
            context,
            GuestStoredFunctionNames.ModuleName,
            GuestStoredFunctionNames.Make,
            graph
        );
        function = BeamStoredFunctionAccess.RebindEnvironment521(context.Runtime, function, graph);
        PersistentArenaHostAccess.Require(ReferenceEquals(graph.Items[0], graph.Items[1]));
        await PersistentArenaHostAccess.Put(
            store,
            context,
            Term.A(PersistentArenaHostNames.Key),
            Term.Tuple(graph, function)
        );

        return (new(graph), new(binary), new(function));
    }
}
