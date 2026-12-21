namespace Erlang.Tests;

internal static class BeamLoaderDependenciesAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(BeamLoaderDependenciesNames.Failure);
    }

    internal static ProcessRuntime Runtime()
    {
        var runtime = new ProcessRuntime(1);
        // Test-owned pure dependency, deliberately NOT a NativeBuiltinCatalog MFA.
        runtime.Modules.Register(
            BeamLoaderDependenciesNames.DependencyModule,
            BeamLoaderDependenciesNames.Answer,
            0,
            (_, _) => ValueTask.FromResult<Term>(Term.I(BeamLoaderDependenciesNames.Expected))
        );

        return runtime;
    }

    internal static PreparedBeamImage Caller(ProcessRuntime runtime, string module, bool declared)
    {
        PreparedBeamImage image = runtime.Modules.PrepareBeam(
            BeamLoaderDependenciesBytes.Caller(module),
            new BeamDependencySelection(declared ? [BeamLoaderDependenciesNames.DependencyModule] : [])
        );
        Require(runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);

        return image;
    }

    internal static ModuleCodeImage Code(ProcessRuntime runtime, PreparedBeamImage image)
        => runtime.Modules.CurrentCodeImage(image.Name)!;

    internal static int ResourceCount(ProcessRuntime runtime)
    {
        object resources = runtime.ReferenceResources;
        object gate = resources.GetType().GetField(BeamLoaderDependenciesNames.Gate,
            BeamLoaderDependenciesNames.Members)!.GetValue(resources)!;
        lock (gate)
            return ((System.Collections.IDictionary)resources.GetType().GetField(BeamLoaderDependenciesNames.Entries,
                BeamLoaderDependenciesNames.Members)!.GetValue(resources)!).Count;
    }

    internal static ValueTask<Term> Native(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            BeamLoaderDependenciesNames.Erlang,
            function,
            arguments
        );

    internal static ValueTask<Term> Prepare(ProcessContext context)
        => Native(
            context,
            BeamLoaderDependenciesNames.Prepare,
            Term.A(BeamLoaderDependenciesNames.TargetModule),
            new BitString(BeamLoaderDependenciesBytes.Target())
        );

    internal static async Task Refuses(ProcessContext context)
    {
        var runtime = context.Runtime;
        var exports = runtime.Modules.Exports.ToHashSet();
        int resources = ResourceCount(runtime);
        bool refused = false;
        try
        {
            _ = await Prepare(context);
        }
        catch (NotSupportedException)
        {
            refused = true;
        }
        Require(refused && exports.SetEquals(runtime.Modules.Exports) && ResourceCount(runtime) == resources
            && !runtime.Modules.HasExport(BeamLoaderDependenciesNames.TargetModule, BeamLoaderDependenciesNames.Run, 0));
    }
}
