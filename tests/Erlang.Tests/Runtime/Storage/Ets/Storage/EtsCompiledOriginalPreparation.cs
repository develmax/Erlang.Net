namespace Erlang.Tests;

internal static class EtsCompiledOriginalPreparation
{
    internal static PreparedBeamImage Prepare(ProcessRuntime owner, ModuleRegistry registry, BeamDependencySelection declared)
    {
        RuntimeBootstrapEtsCompiled419.Register(owner, registry);
        PreparedBeamImage facet = registry.PrepareBeam(EtsCompiledOriginalAccess.Resource(EtsCompiledOriginalNames.FacetBeam), declared);
        EtsCompiledOriginalAccess.Require(facet.Name == EtsCompiledOriginalNames.Ets && facet.NativePrimitiveExports.Count == 3);
        foreach (var s in EtsCompiledOriginalNames.Signatures) EtsCompiledOriginalAccess.Require(facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(e => e.Module == EtsCompiledOriginalNames.Ets).ToArray();
        EtsCompiledOriginalAccess.Require(exports.Length == 5);
        foreach (var e in exports) EtsCompiledOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(e.Module, e.Function, e.Arity), facet));
        foreach (var s in EtsCompiledOriginalNames.Signatures) EtsCompiledOriginalAccess.Require(registry.HasExport(EtsCompiledOriginalNames.Ets, s.Function, s.Arity));
    }

    internal static PreparedBeamImage Prepare171(
        ProcessRuntime owner,
        ModuleRegistry registry,
        BeamDependencySelection declared,
        global::Erlang.Tests.PreparedBeamFixtureScope scope
    )
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(EtsCompiledOriginalAccess.Resource(EtsCompiledOriginalNames.FacetBeam), declared));
        EtsCompiledOriginalAccess.Require(facet.Name == EtsCompiledOriginalNames.Ets && facet.NativePrimitiveExports.Count == 3);
        foreach (var s in EtsCompiledOriginalNames.Signatures) EtsCompiledOriginalAccess.Require(facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return facet;
    }

    internal static void Register171(ProcessRuntime owner, ModuleRegistry registry, BeamDependencySelection declared)
    {
        RuntimeBootstrapEtsCompiled419.Register(owner, registry);
    }
}
