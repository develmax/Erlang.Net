using System.Runtime.ExceptionServices;
using Erlang.Differential;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.DictionaryKeysCountersNames;

namespace Erlang.Tests;

internal static class DictionaryKeysCountersChecks
{
    internal static async Task Counters()
    {
        var errors = new List<Exception>();
        var fixture = new CountersCustodyFixture();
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
     producer.Dispose();
     producer = null;
 },
                fixture.Array,
                CountersCustodyNames.Retired
            );
            Require(!(bool)Property(fixture.Array, CountersCustodyNames.Allocated));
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
                    await actor.DisposeAsync().AsTask().WaitAsync(DictionaryKeysOwnerNames.Deadline);
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            await fixture.Drain(errors);
        }
        Finish(errors);
    }

    internal static Task Regex() => RegexCustodyFixture.Run(async fixture =>
    {
        await Exercise(
            fixture.Runtime,
            fixture.Actor!,
            fixture.Reference,
            fixture.Release,
            fixture.Backing!,
            RegexCustodyNames.Retired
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
            BinaryArenaTestNames.Retired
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
        string retiredName
    )
    {
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugSharing425.Register(runtime, registry));
        using var compiled = GeneratedModuleCompiler.Compile(DictionaryKeysOwnerNames.Source, SourceFile);
        compiled.Definition.Register(runtime.Modules);
        ProcessContext owner = await actor.Ready.WaitAsync(DictionaryKeysOwnerNames.Deadline);
        object heap = Property(owner, DictionaryKeysOwnerNames.Heap);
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
            await actor.Invoke(context =>
            {
                context.Dictionary[Term.A(DictionaryKeysOwnerNames.Stored)] = source;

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
            // Genuine Source get_keys0/1 only returns scalar keys to the Host.
            // No Host resource scope or detached value snapshot is involved.
            Term result = await actor.InvokeAsync(async context =>
                await runtime.Modules.Call(context, DictionaryKeysOwnerNames.Module, DictionaryKeysOwnerNames.KeysEntry));
            Require(result.Equals(Term.I(DictionaryKeysOwnerNames.KeyChecks)));
            Require(!((Task)Property(backing, retiredName)).IsCompleted);
            await actor.Invoke(context =>
            {
                context.Dictionary.Clear();
                Major(heap);

                return true;
            });
            await ((Task)Property(backing, retiredName)).WaitAsync(DictionaryKeysOwnerNames.Deadline);
            GC.KeepAlive(source);
            GC.KeepAlive(identity);
        }
        finally
        {
            // Never hold a temporary frame across actor physical retirement.
            sourceFrame?.Dispose();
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

    private static void Finish(List<Exception> errors)
    {
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors.Count > 1) throw new AggregateException(Failure, errors);
    }
}
