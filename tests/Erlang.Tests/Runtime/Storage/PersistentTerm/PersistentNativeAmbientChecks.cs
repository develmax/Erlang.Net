using System.Runtime.CompilerServices;

namespace Erlang.Tests;

internal static class PersistentNativeAmbientChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(1);
        PreparedBeamImage image = runtime.Modules.PrepareBeam(
            NativeProviderAccess.Resource(PersistentNativeNames.Image),
            new BeamDependencySelection([NativeProviderNames.RuntimeModule])
        );
        PersistentTermHostAccess.Require(runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
        runtime.Modules.Register(
            PersistentNativeNames.Handler,
            ProcessErrorHandlerHostNames.Undefined,
            3,
            static async (context, _) =>
            {
                await context.Runtime.Modules.Call(context, PersistentNativeNames.Module, PersistentNativeNames.Info);

                return Term.A(PersistentNativeNames.Ok);
            }
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var weak = await FirstCall(actor, runtime);
        _ = await actor.Invoke(_ => true);
        // Real undefined-function dispatch installed selectedErrorHandler arguments
        // and host execution-frame AsyncLocals, not a fabricated test ambient slot.
        GuestStoredFunctionAccess.Collected(weak);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<WeakReference<object>> FirstCall(RuntimeNodeFoundationHostActor actor, ProcessRuntime runtime)
        => actor.InvokeAsync(async context =>
        {
            await runtime.Modules.Call(
                context,
                NativeProviderNames.RuntimeModule,
                ProcessErrorHandlerHostNames.ProcessFlag,
                Term.A(ProcessErrorHandlerHostNames.Flag),
                Term.A(PersistentNativeNames.Handler)
            );
            var argument = Term.Tuple(new BitString(new byte[8192]), Term.List(Term.I(4), Term.I(1), Term.I(7)));
            Term result = await runtime.Modules.Call(
                context,
                ProcessErrorHandlerHostNames.MissingModule,
                ProcessErrorHandlerHostNames.MissingFunction,
                argument
            );
            PersistentTermHostAccess.Require(result.Equals(Term.A(PersistentNativeNames.Ok)));

            return new WeakReference<object>(argument);
        });
}
