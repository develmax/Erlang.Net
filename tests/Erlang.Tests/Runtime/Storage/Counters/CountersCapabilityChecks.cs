using System.Reflection;
using static Erlang.Tests.CountersCapabilityNames;
using static Erlang.Tests.NativeResourceLifetimeAccess;

namespace Erlang.Tests;

internal static class CountersCapabilityChecks
{
    internal static Task ExactPublicationAuthority() => CountersCustodyChecks.Run(async fixture =>
    {
        ModuleRegistry registry = fixture.Runtime.Modules;
        ErlangFunction? selected = null;
        using PreparedBeamImage image = CountersOriginalPreparation.Prepare(fixture.Runtime, fixture.Runtime.Modules);
        await fixture.Runtime.InitializeModulesAsync(actual =>
        {
            object execution = Property(image, Execution);
            var primitives = (IReadOnlyDictionary<(string Function, int Arity), ErlangFunction>)Property(execution, Primitives);
            MethodInfo nativeKind = typeof(ModuleRegistry).GetMethod(NativeKind, Members)!;
            foreach (var signature in CountersOriginalNames.NativeSignatures)
            {
                ErlangFunction primitive = primitives[signature];
                Require(nativeKind.Invoke(actual, [execution, primitive])!.ToString() == TrustedKind);
            }
            selected = primitives[(CountersNativeNames.Get, 2)];
            Require(actual.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
        });
        Require(selected is not null);
        await using var purger = new RuntimeNodeFoundationHostActor(fixture.Runtime);
        if (registry.HasOldCode(CountersNativeNames.GuestModule))
        {
            Term purged = await purger.InvokeAsync(async context => await registry.Call(
                context,
                ErlangModuleNames.Module,
                CodePurgeHostNames.Purge,
                Term.A(CountersNativeNames.GuestModule)
            ));
            Require(purged.Equals(Term.A(ErlangBooleanAtoms.True))
                && !registry.HasOldCode(CountersNativeNames.GuestModule));
        }
        _ = registry.DeleteModule(CountersNativeNames.GuestModule);
        registry.Register(
            CountersNativeNames.GuestModule,
            CountersNativeNames.Get,
            2,
            selected!
        );
        // Read policy only: never mutate a capability or create artificial source authority.
        MethodInfo selectedKind = typeof(ModuleRegistry).GetMethod(SelectedKind, Members)!;
        Require(selectedKind.Invoke(registry, [(CountersNativeNames.GuestModule, CountersNativeNames.Get, 2), selected])!.ToString() == OpaqueKind);
    });

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(Failure);
    }
}
