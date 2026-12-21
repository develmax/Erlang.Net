using System.Reflection;
using System.Runtime.ExceptionServices;
using Erlang.Differential;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.DictionaryKeysPayloadNames;

namespace Erlang.Tests;

internal static class DictionaryKeysPayloadChecks
{
    internal static Task Native() => NativeMagicReferenceFixture.Run(async fixture =>
    {
        var failures = new List<Exception>();
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            object payload = fixture.CreatePayload();
            var identity = (ReferenceTerm)Call(fixture.Runtime.ReferenceResources, DictionaryKeysOwnerNames.Make, payload)!;
            actor = new RuntimeNodeFoundationHostActor(fixture.Runtime);
            await Exercise(
                fixture.Runtime,
                actor,
                identity,
                fixture.ReleaseNative,
                payload,
                DictionaryKeysOwnerNames.Retired,
                true
            );
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync().AsTask().WaitAsync(Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
        }
        Finish(failures);
    });

    internal static async Task Atomics()
    {
        var fixture = new AtomicsP2aFixture();
        var failures = new List<Exception>();
        RuntimeNodeFoundationHostActor? actor = null;
        IDisposable? producer = null;
        try
        {
            producer = fixture.Lease(AtomicsP2aNames.ProducerKind);
            actor = new RuntimeNodeFoundationHostActor(fixture.Runtime);
            await Exercise(
                fixture.Runtime,
                actor,
                fixture.Reference,
                () =>
 {
     fixture.ReleaseProducer();
     producer?.Dispose();
     producer = null;
 },
                fixture.Array,
                AtomicsP2aNames.Retired,
                false
            );
            Require(!(bool)Property(fixture.Array, AtomicsP2aNames.Allocated));
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            try
            {
                producer?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                fixture.ReleaseInvocationForShutdown();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync().AsTask().WaitAsync(Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            await fixture.Drain(failures);
        }
        Finish(failures);
    }

    internal static async Task Counters()
    {
        var fixture = new CountersCustodyFixture();
        var failures = new List<Exception>();
        RuntimeNodeFoundationHostActor? actor = null;
        IDisposable? producer = null;
        try
        {
            producer = fixture.Lease(CountersCustodyNames.ProducerKind);
            actor = new RuntimeNodeFoundationHostActor(fixture.Runtime);
            await Exercise(
                fixture.Runtime,
                actor,
                fixture.Reference,
                () =>
 {
     fixture.ReleaseProducer();
     producer?.Dispose();
     producer = null;
 },
                fixture.Array,
                CountersCustodyNames.Retired,
                false
            );
            Require(!(bool)Property(fixture.Array, CountersCustodyNames.Allocated));
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            try
            {
                producer?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                fixture.ReleaseInvocationForShutdown();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync().AsTask().WaitAsync(Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            await fixture.Drain(failures);
        }
        Finish(failures);
    }

    internal static Task Regex() => RegexCustodyFixture.Run(async fixture =>
    {
        await Exercise(
            fixture.Runtime,
            fixture.Actor!,
            fixture.Reference,
            fixture.Release,
            fixture.Backing!,
            RegexCustodyNames.Retired,
            false
        );
        Require((bool)Property(fixture.Backing!, RegexCustodyNames.Freed));
    });

    internal static Task Binary() => BinaryArenaFixture.Run(
        new BitString([120]),
        async fixture =>
    {
        await Exercise(
            fixture.Runtime,
            fixture.Actor!,
            fixture.Reference,
            fixture.Release,
            fixture.BackingOwner,
            BinaryArenaTestNames.Retired,
            false
        );
        Require((bool)Property(fixture.BackingOwner, BinaryArenaTestNames.Freed));
    }
    );

    private static async Task Exercise(
        ProcessRuntime runtime,
        RuntimeNodeFoundationHostActor actor,
        ReferenceTerm identity,
        Action releaseProducer,
        object backing,
        string retiredName,
        bool native
    )
    {
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugSharing425.Register(runtime, registry));
        using var compiled = GeneratedModuleCompiler.Compile(Source, DictionaryKeysPayloadNames.File);
        compiled.Definition.Register(runtime.Modules);
        AssertCanonical(runtime.Modules, compiled.Definition);
        ProcessContext context = await actor.Ready.WaitAsync(Deadline);
        object heap = Property(context, DictionaryKeysOwnerNames.Heap);
        IDisposable? sourceFrame = null;
        try
        {
            sourceFrame = (IDisposable)Call(heap, DictionaryKeysOwnerNames.Enter)!;
            int slot = (int)Call(sourceFrame, DictionaryKeysOwnerNames.Reserve)!;
            Call(
                sourceFrame,
                DictionaryKeysOwnerNames.Set,
                slot,
                identity
            );
            var source = (ReferenceTerm)Call(sourceFrame, DictionaryKeysOwnerNames.Read, slot)!;
            await actor.Invoke(owner =>
            {
                // Setup-only public transport; no Host value escapes this scope.
                using NativeTermHostScope524? setup = native ? new NativeTermHostScope524(runtime) : null;
                Require(owner.Dictionary.Count == 0);
                owner.Dictionary[source] = Term.I(Value);

                return true;
            });
            releaseProducer();
            Call(sourceFrame, DictionaryKeysOwnerNames.Clear, slot);
            await actor.Invoke(_ =>
 {
     Major(heap);

     return true;
 });
            bool stale = false;
            try
            {
                _ = source.Words;
            }
            catch (ObjectDisposedException)
            {
                stale = true;
            }
            Require(stale);
            sourceFrame.Dispose();
            sourceFrame = null;
            Require(!((Task)Property(backing, retiredName)).IsCompleted);

            // No resource-bearing Term crosses to the Host. Both get_keys calls
            // happen before Source adds its held-selected-list dictionary entry.
            Term selected = await actor.InvokeAsync(async owner => await runtime.Modules.Call(owner, DictionaryKeysPayloadNames.Module, Select));
            Require(selected.Equals(Term.I(Words)));
            await actor.Invoke(_ =>
 {
     Major(heap);

     return true;
 });
            Require(!((Task)Property(backing, retiredName)).IsCompleted);
            Term probe = await actor.InvokeAsync(async owner => await runtime.Modules.Call(owner, DictionaryKeysPayloadNames.Module, Probe));
            Require(probe.Equals(Term.I(Words)));
            await actor.Invoke(_ =>
 {
     Major(heap);

     return true;
 });
            Require(!((Task)Property(backing, retiredName)).IsCompleted);
            Term dropped = await actor.InvokeAsync(async owner => await runtime.Modules.Call(owner, DictionaryKeysPayloadNames.Module, Drop));
            Require(dropped.Equals(Term.I(0)));
            // Drop's Source local frame has returned; only genuine heap GC can
            // release otherwise unreachable source/result headers now.
            await actor.Invoke(_ =>
 {
     Major(heap);

     return true;
 });
            await ((Task)Property(backing, retiredName)).WaitAsync(Deadline);
            AssertCanonical(runtime.Modules, compiled.Definition);
            GC.KeepAlive(source);
            GC.KeepAlive(identity);
        }
        finally
        {
            // Never leave a temporary source frame across physical actor Done.
            sourceFrame?.Dispose();
        }
    }

    private static void AssertCanonical(ModuleRegistry registry, object sourceOwner)
    {
        foreach (string entry in new[] { Select, Probe, Drop })
            Require(ReferenceEquals(registry.SourceOwner(DictionaryKeysPayloadNames.Module, entry, 0), sourceOwner));
        var functions = (Dictionary<(string Module, string Function, int Arity), ErlangFunction>)typeof(ModuleRegistry)
            .GetField(Functions, Members)!.GetValue(registry)!;
        MethodInfo selected = typeof(ModuleRegistry).GetMethod(Selected, Members)!;
        foreach (int arity in new[] { 0, 1 })
        {
            var key = (ErlangModule, GetKeys, arity);
            Require(registry.SourceOwner(ErlangModule, GetKeys, arity) is null);
            object mode = selected.Invoke(registry, [key, functions[key]])!;
            Require(mode.ToString() == LocalDictionary);
        }
    }

    private static void Major(object heap)
        => Call(
            heap,
            DictionaryKeysOwnerNames.Major,
            true,
            ushort.MaxValue
        );

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(Failure);
    }

    private static void Finish(List<Exception> failures)
    {
        if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1) throw new AggregateException(failures);
    }
}
