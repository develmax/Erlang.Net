using System.Runtime.CompilerServices;

namespace Erlang.Tests;

internal static class EtsCompiledLifetimeChecks
{
    internal static async Task Run()
    {
        var runtime = new ProcessRuntime(1);
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            await EtsCompiledAccess.Initialize(runtime);
            actor = new(runtime);
            var held = await Create(actor);
            _ = await actor.Invoke(_ => true);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            EtsCompiledAccess.Require(Alive(held.Literal));
            await actor.InvokeAsync(async context =>
            {
                Term result = await EtsCompiledAccess.Call(
                    context,
                    EtsCompiledTestNames.Run,
                    Term.List(Term.I(1)),
                    held.Program,
                    Nil.Value
                );
                EtsCompiledAccess.Require(Cons.Items(result).Single() is BitString { BitLength: 4096 });

                return true;
            });
            _ = await actor.Invoke(_ => true);
            await runtime.DisposeAsync();
            await actor.DisposeAsync();
            GuestStoredFunctionAccess.Collected(held.Literal);
            EtsCompiledAccess.Require(runtime.ReferenceResources.LiveResources == 0);
            GC.KeepAlive(held.Program); // A retained closed magic ref must not keep its program literals alive.
        }
        finally
        {
            try
            {
                if (actor is not null) await actor.DisposeAsync();
            }
            finally
            {
                await runtime.DisposeAsync();
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Alive(WeakReference<object> value) => value.TryGetTarget(out _);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<(Term Program, WeakReference<object> Literal)> Create(RuntimeNodeFoundationHostActor actor)
        => actor.InvokeAsync(async context =>
        {
            var value = new BitString(new byte[512]);
            Term specification = Term.List(Term.Tuple(Term.A(EtsCompiledTestNames.Wildcard), Nil.Value,
                Term.List(Term.Tuple(Term.A(EtsCompiledTestNames.Const), value))));
            Term program = await EtsCompiledAccess.Call(context, EtsCompiledTestNames.Compile, specification);

            return (program, new WeakReference<object>(value));
        });
}
