namespace Erlang.Tests;

internal static class NativeProviderChecks
{
    internal static async Task DefaultUnchanged()
    {
        await using var plain = new ProcessRuntime();
        // This unchanged existing two-argument default literal must remain unambiguous.
        await using var oldFactory = await ProcessRuntime.CreateAsync(NativeProviderAccess.Empty(), default);
        await using var none = await ProcessRuntime.CreateAsync(NativeProviderAccess.Empty(), RuntimeNativePrimitives.None, CancellationToken.None);
        NativeProviderAccess.Require(plain.Modules.Exports.ToHashSet().SetEquals(oldFactory.Modules.Exports)
            && oldFactory.Modules.Exports.ToHashSet().SetEquals(none.Modules.Exports)
            && plain.NativePrimitives.Bindings.Count == 0 && oldFactory.NativePrimitives.Bindings.Count == 0
            && none.NativePrimitives.Selection == RuntimeNativePrimitives.None);
    }

    internal static async Task ConfiguredActual()
    {
        await using var runtime = new ProcessRuntime();
        await NativeProviderAccess.Enable(runtime);
        NativeProviderAccess.Both(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Task<Term> Call(string name, params Term[] args) => runtime.Modules.Call(
                context,
                NativeProviderNames.Module,
                name,
                args
            ).AsTask();
            Term key = Term.I(408), value = Term.Tuple(Term.I(1));
            await Call(NativeProviderNames.Put, key, value);
            NativeProviderAccess.Require((await Call(NativeProviderNames.Get, key)).Equals(value));
            await Call(NativeProviderNames.PutNew, key, value);
            bool conflict = false;
            try
            {
                await Call(NativeProviderNames.PutNew, key, Term.I(2));
            }
            catch (ErlangException error)
            {
                conflict = NativeProviderAccess.NativeError(error, NativeProviderNames.PutNew);
            }
            NativeProviderAccess.Require(conflict);
            NativeProviderAccess.Require((await Call(NativeProviderNames.Get)) is Cons);
            NativeProviderAccess.Require((await Call(NativeProviderNames.Erase, key)).Equals(Term.A(ErlangBooleanAtoms.True)));
            NativeProviderAccess.Require((await Call(NativeProviderNames.Erase, key)).Equals(Term.A(ErlangBooleanAtoms.False)));
            Term fallback = Term.Tuple(Term.I(99));
            NativeProviderAccess.Require(ReferenceEquals(fallback, await Call(NativeProviderNames.Get, key, fallback)));
            bool missing = false;
            try
            {
                await Call(NativeProviderNames.Get, key);
            }
            catch (ErlangException error)
            {
                missing = NativeProviderAccess.NativeError(error, NativeProviderNames.Get);
            }
            NativeProviderAccess.Require(missing);

            Task<Term> Ets(string name, params Term[] args) => runtime.Modules.Call(
                context,
                NativeProviderNames.Ets,
                name,
                args
            ).AsTask();
            Term table = await Ets(
                NativeProviderNames.New,
                Term.A(NativeProviderNames.Table),
                Cons.From([Term.A(NativeProviderNames.NamedTable), Term.A(NativeProviderNames.Public), Term.A(NativeProviderNames.Set)])
            );
            NativeProviderAccess.Require(await Ets(NativeProviderNames.Whereis, table) is ReferenceTerm);
            await Ets(NativeProviderNames.Insert, table, Term.Tuple(Term.I(1), Term.I(2)));
            NativeProviderAccess.Require((await Ets(NativeProviderNames.Member, table, Term.I(1))).Equals(Term.A(ErlangBooleanAtoms.True)));
            NativeProviderAccess.Require((await Ets(NativeProviderNames.Lookup, table, Term.I(1))) is Cons);
            Term spec = Cons.From([Term.Tuple(
                Term.Tuple(Term.A(NativeProviderNames.MatchFirst), Term.A(NativeProviderNames.MatchSecond)),
                Nil.Value,
                Cons.From([Term.A(NativeProviderNames.MatchWhole)])
            )]);
            NativeProviderAccess.Require((await Ets(NativeProviderNames.Select, table, spec)) is Cons);
            await Ets(NativeProviderNames.Delete, table, Term.I(1));
            NativeProviderAccess.Require((await Ets(NativeProviderNames.Lookup, table, Term.I(1))) is Nil);
            await Ets(NativeProviderNames.Delete, table);

            return true;
        });
    }

    internal static async Task InvalidAndForeign()
    {
        await using var runtime = new ProcessRuntime();
        await using var foreign = new ProcessRuntime();
        var before = runtime.Modules.Exports.ToHashSet();
        bool unknown = false, wrongOwner = false;
        try
        {
            RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, (RuntimeNativePrimitives)4);
        }
        catch (ArgumentOutOfRangeException)
        {
            unknown = true;
        }
        try
        {
            RuntimeNativePrimitiveProviders.Register(runtime, foreign.Modules, NativeProviderNames.Providers);
        }
        catch (ArgumentException)
        {
            wrongOwner = true;
        }
        NativeProviderAccess.Require(unknown && wrongOwner && before.SetEquals(runtime.Modules.Exports)
            && runtime.NativePrimitives.Bindings.Count == 0 && foreign.NativePrimitives.Bindings.Count == 0);
        await NativeProviderAccess.Enable(runtime);
        await using var foreignActor = new RuntimeNodeFoundationHostActor(foreign);
        await foreignActor.InvokeAsync(async context =>
        {
            bool persistentRefused = false, etsRefused = false;
            try
            {
                await runtime.Modules.Call(
                    context,
                    NativeProviderNames.Module,
                    NativeProviderNames.Get,
                    Term.I(1),
                    Nil.Value
                );
            }
            catch (InvalidOperationException)
            {
                persistentRefused = true;
            }
            try
            {
                await runtime.Modules.Call(
                    context,
                    NativeProviderNames.Ets,
                    NativeProviderNames.Whereis,
                    Term.A(NativeProviderNames.Table)
                );
            }
            catch (ArgumentException)
            {
                etsRefused = true;
            }
            NativeProviderAccess.Require(persistentRefused && etsRefused && foreign.NativePrimitives.Bindings.Count == 0);

            return true;
        });
    }

    internal static async Task ExistingSourceRefused()
    {
        await using var runtime = new ProcessRuntime();
        object owner = new();
        await runtime.InitializeModulesAsync(registry => registry.RegisterSource(
            NativeProviderNames.Module,
            NativeProviderNames.Get,
            1,
            (_, _) => ValueTask.FromResult<Term>(Term.A(NativeProviderNames.PureMarker)),
            owner
        ));
        bool refused = false;
        try
        {
            await NativeProviderAccess.Enable(runtime);
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        NativeProviderAccess.Require(refused && runtime.NativePrimitives.Bindings.Count == 0
            && ReferenceEquals(runtime.Modules.SourceOwner(NativeProviderNames.Module, NativeProviderNames.Get, 1), owner)
            && !NativeProviderAccess.Has(runtime, NativeProviderNames.Put, 2)
            && !runtime.Modules.Exports.Any(item => item.Module == NativeProviderNames.Ets));
    }

    internal static async Task IdempotentAndDriftRefused()
    {
        await using var runtime = new ProcessRuntime();
        await NativeProviderAccess.Enable(runtime);
        var before = runtime.Modules.Exports.ToHashSet();
        await NativeProviderAccess.Enable(runtime);
        NativeProviderAccess.Require(before.SetEquals(runtime.Modules.Exports));
        NativeProviderAccess.Both(runtime);
        runtime.Modules.DeleteModule(NativeProviderNames.Module);
        runtime.Modules.Register(
            NativeProviderNames.Module,
            NativeProviderNames.Get,
            1,
            (_, _) => ValueTask.FromResult<Term>(Term.A(NativeProviderNames.PureMarker))
        );
        NativeProviderAccess.Require(runtime.NativePrimitives.Bindings.Count == NativeProviderNames.EtsCount
            && runtime.NativePrimitives.Selection == RuntimeNativePrimitives.EtsStorageCore);
        bool refused = false;
        try
        {
            await NativeProviderAccess.Enable(runtime);
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        NativeProviderAccess.Require(refused && runtime.NativePrimitives.Bindings.Count == NativeProviderNames.EtsCount);
    }

    internal static async Task OuterRollback()
    {
        await using var runtime = new ProcessRuntime();
        var before = runtime.Modules.Exports.ToHashSet();
        var sentinel = new InvalidOperationException(NativeProviderNames.RollbackMarker);
        bool failed = false;
        try
        {
            await runtime.InitializeModulesAsync(registry =>
            {
                RuntimeNativePrimitiveProviders.Register(runtime, registry, NativeProviderNames.Providers);
                throw sentinel;
            });
        }
        catch (InvalidOperationException error)
        {
            failed = ReferenceEquals(error, sentinel);
        }
        NativeProviderAccess.Require(failed && before.SetEquals(runtime.Modules.Exports) && runtime.NativePrimitives.Bindings.Count == 0);
        await NativeProviderAccess.Enable(runtime);
        NativeProviderAccess.Both(runtime);
        // A later package failure must also roll back the earlier package in this same selection.
        await using var occupied = new ProcessRuntime();
        occupied.Modules.Register(
            NativeProviderNames.Ets,
            NativeProviderNames.Lookup,
            2,
            (_, _) => ValueTask.FromResult<Term>(Nil.Value)
        );
        bool atomic = false;
        try
        {
            await NativeProviderAccess.Enable(occupied);
        }
        catch (InvalidOperationException)
        {
            atomic = true;
        }
        NativeProviderAccess.Require(atomic && !NativeProviderAccess.Has(occupied, NativeProviderNames.Get, 1)
            && occupied.NativePrimitives.Bindings.Count == 0);
    }

    internal static async Task WholeStubRefused()
    {
        await using var runtime = new ProcessRuntime();
        await NativeProviderAccess.Enable(runtime);
        var before = runtime.Modules.Exports.ToHashSet();
        string[] declared = System.Text.Json.JsonSerializer.Deserialize<string[]>(LibraryDependencyOriginalHostChecks.ReadRetainedResource(
            LibraryDependencyOriginalNames.Dependencies
        ))!;
        var dependencies = new BeamDependencySelection(declared);
        // The original persistent image now has all seven real native bodies.
        // Preparing it is still nonpublishing; the whole ETS image remains held.
        var persistent = runtime.Modules.PrepareBeam(NativeProviderAccess.Resource(NativeProviderNames.WholeImage), dependencies);
        NativeProviderAccess.Require(persistent.NativePrimitiveExports.Count == PersistentNativeNames.NativeCount
            && PersistentNativeNames.Signatures.All(signature => persistent.NativePrimitiveExports.Contains(signature))
            && before.SetEquals(runtime.Modules.Exports));
        bool refused = false;
        try
        {
            _ = runtime.Modules.PrepareBeam(NativeProviderAccess.Resource(NativeProviderNames.EtsImage), dependencies);
        }
        catch (NotSupportedException)
        {
            refused = true;
        }
        NativeProviderAccess.Require(refused && before.SetEquals(runtime.Modules.Exports));
        NativeProviderAccess.Both(runtime);
    }

    internal static async Task Lifecycle()
    {
        var runtime = new ProcessRuntime();
        await NativeProviderAccess.Enable(runtime);
        var writer = new RuntimeNodeFoundationHostActor(runtime);
        try
        {
            await writer.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                NativeProviderNames.Module,
                NativeProviderNames.Put,
                Term.I(1),
                Term.Tuple(Term.I(408))
            ));
            await writer.DisposeAsync();
            await using var reader = new RuntimeNodeFoundationHostActor(runtime);
            await reader.InvokeAsync(async context =>
            {
                NativeProviderAccess.Require((await runtime.Modules.Call(
                    context,
                    NativeProviderNames.Module,
                    NativeProviderNames.Get,
                    Term.I(1)
                )).Equals(Term.Tuple(Term.I(408))));
                await runtime.Modules.Call(
                    context,
                    NativeProviderNames.Module,
                    NativeProviderNames.Erase,
                    Term.I(1)
                );

                return true;
            });
            await runtime.DisposeAsync();
            bool refused = false;
            try
            {
                RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, NativeProviderNames.Providers);
            }
            catch (ObjectDisposedException)
            {
                refused = true;
            }
            NativeProviderAccess.Require(refused);
        }
        finally
        {
            await writer.DisposeAsync();
            await runtime.DisposeAsync();
        }
    }

    internal static async Task FactoryGuards()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        bool stopped = false, unknown = false;
        try
        {
            await ProcessRuntime.CreateAsync(NativeProviderAccess.Empty(), NativeProviderNames.Providers, canceled.Token);
        }
        catch (OperationCanceledException)
        {
            stopped = true;
        }
        try
        {
            await ProcessRuntime.CreateAsync(NativeProviderAccess.Empty(), (RuntimeNativePrimitives)4, CancellationToken.None);
        }
        catch (ArgumentOutOfRangeException)
        {
            unknown = true;
        }
        NativeProviderAccess.Require(stopped && unknown);
        await using var selected = await ProcessRuntime.CreateAsync(NativeProviderAccess.Empty(),
            NativeProviderNames.Providers, CancellationToken.None);
        NativeProviderAccess.Both(selected);
    }
}
