using Erlang;
namespace Erlang.Tests;

internal static class EtsMutationsAdmissionChecks
{
    internal static async Task Rights()
    {
        await using var runtime = new ProcessRuntime();
        EtsMutationsChecks.Register(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsMutationsNames.Ets,
            EtsMutationsNames.New,
            Term.A(EtsMutationsNames.Table),
            Term.List(Term.A(EtsMutationsNames.Protected))
        ));
        Term row = Term.Tuple(Term.I(1), Term.I(10));
        _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsMutationsNames.Ets,
            EtsMutationsNames.Insert,
            table,
            row
        ));
        try
        {
            await other.InvokeAsync(async c =>
            {
                foreach (string function in new[] { EtsMutationsNames.InsertNew, EtsMutationsNames.Take, EtsMutationsNames.DeleteObject })
                    await EtsSelectAccess.BadArgument(() => runtime.Modules.Call(
                        c,
                        EtsMutationsNames.Ets,
                        function,
                        table,
                        function == EtsMutationsNames.Take ? Term.I(1) : row
                    ));
                await EtsSelectAccess.BadArgument(() => runtime.Modules.Call(
                    c,
                    EtsMutationsNames.Ets,
                    EtsMutationsNames.Update,
                    table,
                    Term.I(1),
                    Term.Tuple(Term.I(2), Term.I(11))
                ));
                await EtsSelectAccess.BadArgument(() => runtime.Modules.Call(
                    c,
                    EtsMutationsNames.Ets,
                    EtsMutationsNames.Update,
                    table,
                    Term.I(1),
                    Term.Tuple(Term.I(2), Term.I(11)),
                    row
                ));

                return true;
            });
            EtsMutationsChecks.Require((await owner.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsMutationsNames.Ets,
                EtsMutationsNames.Lookup,
                table,
                Term.I(1)
            ))).Equals(Term.List(row)));
        }
        finally
        {
            _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsMutationsNames.Ets,
                EtsMutationsNames.Delete,
                table
            ));
        }
    }

    internal static async Task Registration()
    {
        await using var runtime = new ProcessRuntime();
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        await using var foreign = new ProcessRuntime();
        bool refused = false;
        try
        {
            RuntimeBootstrapEtsMutations414.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        EtsMutationsChecks.Require(refused);
        runtime.Modules.Register(
            EtsMutationsNames.Ets,
            EtsMutationsNames.Update,
            4,
            (_, _) => ValueTask.FromResult<Term>(Nil.Value)
        );
        refused = false;
        try
        {
            RuntimeBootstrapEtsMutations414.Register(runtime, runtime.Modules);
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        EtsMutationsChecks.Require(refused && runtime.NativePrimitives.Bindings.Count == 11
            && !runtime.Modules.HasExport(EtsMutationsNames.Ets, EtsMutationsNames.InsertNew, 2)
            && !runtime.Modules.HasExport(EtsMutationsNames.Ets, EtsMutationsNames.Take, 2)
            && !runtime.Modules.HasExport(EtsMutationsNames.Ets, EtsMutationsNames.DeleteObject, 2)
            && !runtime.Modules.HasExport(EtsMutationsNames.Ets, EtsMutationsNames.Update, 3)
            && runtime.Modules.HasExport(EtsMutationsNames.Ets, EtsMutationsNames.Update, 4));
    }
}
