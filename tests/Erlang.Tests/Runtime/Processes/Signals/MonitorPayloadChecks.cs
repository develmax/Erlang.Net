using System.Reflection;
using System.Runtime.ExceptionServices;
using Erlang.Differential;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.MonitorPayloadTestNames;

namespace Erlang.Tests;

internal static class MonitorPayloadChecks
{
    internal static Task Run(MonitorPayloadMode mode, string family) => family switch
    {
        MonitorPayloadTestNames.NativeFamily => Native(mode),
        MonitorPayloadTestNames.AtomicsFamily => Atomics(mode),
        MonitorPayloadTestNames.CountersFamily => Counters(mode),
        MonitorPayloadTestNames.RegexFamily => Regex(mode),
        MonitorPayloadTestNames.BinaryFamily => Binary(mode),
        _ => throw new ArgumentOutOfRangeException(nameof(family))
    };

    private static Task Native(MonitorPayloadMode mode) => NativeMagicReferenceFixture.Run(async fixture =>
    {
        var errors = new List<Exception>();
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            object payload = fixture.CreatePayload();
            var reference = (ReferenceTerm)Call(fixture.Runtime.ReferenceResources, NativeMakeReference, payload)!;
            actor = new(fixture.Runtime);
            await Exercise(
                fixture.Runtime,
                actor,
                reference,
                fixture.ReleaseNative,
                payload,
                NativeRetired,
                mode,

                true
            );
        }
        catch (Exception error)
        {
            errors.Add(error);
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
                    errors.Add(error);
                }
        }
        Finish(errors);
    });

    private static async Task Atomics(MonitorPayloadMode mode)
    {
        var fixture = new AtomicsP2aFixture();
        var errors = new List<Exception>();
        RuntimeNodeFoundationHostActor? actor = null;
        IDisposable? producer = null;
        try
        {
            producer = fixture.Lease(AtomicsP2aNames.ProducerKind);
            actor = new(fixture.Runtime);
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
                mode,

                false,
                fixture.ReleaseInvocationForShutdown
            );
        }
        catch (Exception error)
        {
            errors.Add(error);
        }
        finally
        {
            try
            {
                producer?.Dispose();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync().AsTask().WaitAsync(Deadline);
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            await fixture.Drain(errors);
        }
        Finish(errors);
    }

    private static async Task Counters(MonitorPayloadMode mode)
    {
        var fixture = new CountersCustodyFixture();
        var errors = new List<Exception>();
        RuntimeNodeFoundationHostActor? actor = null;
        IDisposable? producer = null;
        try
        {
            producer = fixture.Lease(CountersCustodyNames.ProducerKind);
            actor = new(fixture.Runtime);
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
                mode,

                false,
                fixture.ReleaseInvocationForShutdown
            );
        }
        catch (Exception error)
        {
            errors.Add(error);
        }
        finally
        {
            try
            {
                producer?.Dispose();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync().AsTask().WaitAsync(Deadline);
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            await fixture.Drain(errors);
        }
        Finish(errors);
    }

    private static Task Regex(MonitorPayloadMode mode) => RegexCustodyFixture.Run(fixture => Exercise(
        fixture.Runtime,
        fixture.Actor!,
        fixture.Reference,
        fixture.Release,
        fixture.Backing!,
        RegexCustodyNames.Retired,
        mode,

        false
    ));

    private static Task Binary(MonitorPayloadMode mode) => BinaryArenaFixture.Run(
        new BitString([120]),
        fixture => Exercise(
            fixture.Runtime,
            fixture.Actor!,
            fixture.Reference,
            fixture.Release,
            fixture.BackingOwner,
            BinaryArenaTestNames.Retired,
            mode,

            false
        )
    );

    private static async Task Exercise(
        ProcessRuntime runtime,
        RuntimeNodeFoundationHostActor actor,
        ReferenceTerm reference,
        Action releaseProducer,
        object backing,
        string retiredName,
        MonitorPayloadMode mode,
        bool nativeScope,
        Action? releaseInvocationForShutdown = null
    )
    {
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugSharing425.Register(runtime, registry));
        using PreparedBeamImage counters = CountersOriginalPreparation.Prepare(runtime, runtime.Modules);
        await runtime.InitializeModulesAsync(registry =>
        {
            Require(registry.PublishPreparedBeam(counters).Status == BeamPublicationStatus.Published);
            CountersOriginalPreparation.AssertPublished(registry, counters);
        });
        using var compiled = GeneratedModuleCompiler.Compile(Source, MonitorPayloadTestNames.File);
        compiled.Definition.Register(runtime.Modules);
        ProcessContext context = await actor.Ready.WaitAsync(Deadline);
        object heap = Property(context, NativeMagicReferenceNames.Heap);
        ReferenceTerm? staleSource = null;
        await actor.Invoke(owner =>
        {
            using NativeTermHostScope524? host = nativeScope ? new(runtime) : null;
            owner.Dictionary[Term.A(Stored)] = reference;
            var data = (Dictionary<Term, Term>)typeof(ProcessDictionary)
                .GetField(DictionaryData, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner.Dictionary)!;
            staleSource = (ReferenceTerm)data[Term.A(Stored)];

            return true;
        });
        releaseProducer();
        // This is the actual generated Source body and canonical monitor/3;
        // no manual OwnedInvocation or public callback is promoted to Source.
        _ = await actor.InvokeAsync(async owner => await runtime.Modules.Call(owner, MonitorPayloadTestNames.Module, Arm));
        await actor.Invoke(_ =>
        {
            Major(heap);

            return true;
        });
        bool stale = false;
        try
        {
            _ = staleSource!.Words;
        }
        catch (ObjectDisposedException)
        {
            stale = true;
        }
        Require(stale && !((Task)Property(backing, retiredName)).IsCompleted);
        if (mode == MonitorPayloadMode.Down)
        {
            Term value = await actor.InvokeAsync(async owner => await runtime.Modules.Call(owner, MonitorPayloadTestNames.Module, Take));
            Require(value.Equals(Term.A(ErlangBooleanAtoms.True)));
            await actor.Invoke(_ =>
            {
                Major(heap);

                return true;
            });
        }
        else if (mode == MonitorPayloadMode.Cancel)
        {
            Term value = await actor.InvokeAsync(async owner => await runtime.Modules.Call(owner, MonitorPayloadTestNames.Module, Cancel));
            Require(value.Equals(Term.A(ErlangBooleanAtoms.True)));
            await actor.Invoke(_ =>
            {
                Major(heap);

                return true;
            });
        }
        else if (mode == MonitorPayloadMode.OwnerExit)
            await actor.DisposeAsync().AsTask().WaitAsync(Deadline);
        else
        {
            releaseInvocationForShutdown?.Invoke();
            await runtime.DisposeAsync().AsTask().WaitAsync(Deadline);
        }
        await ((Task)Property(backing, retiredName)).WaitAsync(Deadline);
        GC.KeepAlive(staleSource);
        GC.KeepAlive(reference);
    }

    private static void Major(object heap)
        => Call(
            heap,
            MajorCollect,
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
        if (failures.Count > 1) throw new AggregateException(Failure, failures);
    }
}
