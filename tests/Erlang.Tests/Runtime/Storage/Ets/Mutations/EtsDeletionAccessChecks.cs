using Erlang;

namespace Erlang.Tests;

internal static class EtsDeletionAccessChecks
{
    internal static async Task Permissions()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry =>
        {
            RuntimeNativePrimitiveProviders.Register(runtime, registry, RuntimeNativePrimitives.EtsStorageCore);
            RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        });
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(runtime);
        foreach (string access in new[] { EtsDeletionNames.Private, EtsDeletionNames.Protected })
        {
            Term table = await owner.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                EtsDeletionNames.Ets,
                EtsDeletionNames.New,
                Term.A(EtsDeletionNames.Table),
                Term.List(Term.A(access))
            ));
            Term value = Term.Tuple(Term.I(1), Term.A(EtsDeletionNames.Keep));
            _ = await owner.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                EtsDeletionNames.Ets,
                EtsDeletionNames.Insert,
                table,
                value
            ));
            foreach (string function in new[] { EtsDeletionNames.InternalDelete, EtsDeletionNames.DeleteAll })
            {
                bool refused = await other.InvokeAsync(async context =>
                {
                    try
                    {
                        _ = await runtime.Modules.Call(
                            context,
                            EtsDeletionNames.Ets,
                            function,
                            table,
                            Term.A(EtsDeletionNames.Undefined)
                        );
                    }
                    catch (ErlangException failure) when (failure.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
                    {
                        return true;
                    }

                    return false;
                });
                Require(refused);
            }
            Term retained = await owner.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                EtsDeletionNames.Ets,
                EtsDeletionNames.Lookup,
                table,
                Term.I(1)
            ));
            Require(retained.Equals(Term.List(value)));
            _ = await owner.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                EtsDeletionNames.Ets,
                EtsDeletionNames.Delete,
                table
            ));
        }
    }

    internal static async Task Registration()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeNativePrimitiveProviders.Register(
            runtime, registry, RuntimeNativePrimitives.EtsStorageCore));
        await using var foreign = new ProcessRuntime();
        bool foreignRefused = false;
        try
        {
            RuntimeBootstrapEtsDeletion.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            foreignRefused = true;
        }
        Require(foreignRefused);
        runtime.Modules.Register(
            EtsDeletionNames.Ets,
            EtsDeletionNames.DeleteAll,
            2,
            (_, _) => ValueTask.FromResult<Term>(Nil.Value)
        );
        bool conflictRefused = false;
        try
        {
            RuntimeBootstrapEtsDeletion.Register(runtime, runtime.Modules);
        }
        catch (InvalidOperationException)
        {
            conflictRefused = true;
        }
        Require(conflictRefused
            && !runtime.Modules.HasExport(EtsDeletionNames.Ets, EtsDeletionNames.InternalDelete, 2)
            && runtime.Modules.HasExport(EtsDeletionNames.Ets, EtsDeletionNames.DeleteAll, 2)
            && runtime.NativePrimitives.Bindings.Count == 11);
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsDeletionNames.Failure);
    }
}
