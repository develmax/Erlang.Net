using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Erlang;
namespace Erlang.Tests;

internal static class AtomicsHostChecks
{
    internal static async Task AdmissionAndValues()
    {
        await using var runtime = await AtomicsHostAccess.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term reference = await AtomicsHostAccess.Call(
            actor,
            runtime,
            AtomicsHostNames.New,
            Term.I(3),
            Nil.Value
        );
        AtomicsHostAccess.Require(reference is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Atomics413 });
        _ = await AtomicsHostAccess.Call(
            actor,
            runtime,
            AtomicsHostNames.Put,
            reference,
            Term.I(1),
            Term.I(long.MaxValue)
        );
        Term wrapped = await AtomicsHostAccess.Call(
            actor,
            runtime,
            AtomicsHostNames.AddGet,
            reference,
            Term.I(1),
            Term.I(1)
        );
        AtomicsHostAccess.Require(wrapped.Equals(Term.I(long.MinValue)));
        MapTerm info = (MapTerm)await AtomicsHostAccess.Call(
            actor,
            runtime,
            AtomicsHostNames.Info,
            reference
        );
        AtomicsHostAccess.Require(info.TryGet(Term.A(AtomicsHostNames.Memory), out Term? memory)
            && memory is Integer originalBytes
            && originalBytes.Value + System.Runtime.InteropServices.Marshal.OffsetOf(
                typeof(ProcessRuntime).Assembly.GetType(AtomicsHostNames.MagicHeaderType586, true)!,
                AtomicsHostNames.DestructorField586
            ).ToInt64() == runtime.AtomicsStorage413.OwnedNativeBytes);
        AtomicsHostAccess.Require(runtime.AtomicsStorage413.Created == 1 && runtime.AtomicsStorage413.LiveArrays == 1
            && runtime.AtomicsStorage413.ActiveInvocations == 0);
    }

    internal static async Task ConcurrentTickets()
    {
        await using var runtime = await AtomicsHostAccess.Create();
        var actors = Enumerable.Range(0, AtomicsHostNames.Workers).Select(_ => new RuntimeNodeFoundationHostActor(runtime)).ToArray();
        try
        {
            Term reference = await AtomicsHostAccess.Call(
                actors[0],
                runtime,
                AtomicsHostNames.New,
                Term.I(1),
                Nil.Value
            );
            var tasks = actors.Select(actor => actor.InvokeAsync(async context =>
            {
                var values = new long[AtomicsHostNames.Iterations];
                for (int index = 0; index < values.Length; index++)
                    values[index] = (long)((Integer)await runtime.Modules.Call(
                        context,
                        AtomicsHostNames.Atomics,
                        AtomicsHostNames.AddGet,
                        reference,
                        Term.I(1),
                        Term.I(1)
                    )).Value;

                return values;
            })).ToArray();
            long[] tickets = (await Task.WhenAll(tasks)).SelectMany(values => values).Order().ToArray();
            AtomicsHostAccess.Require(tickets.SequenceEqual(Enumerable.Range(1,
                AtomicsHostNames.Workers * AtomicsHostNames.Iterations).Select(value => (long)value)));
            Term actual = await AtomicsHostAccess.Call(
                actors[0],
                runtime,
                AtomicsHostNames.Get,
                reference,
                Term.I(1)
            );
            AtomicsHostAccess.Require(actual.Equals(Term.I(tickets.Length)));
        }
        finally
        {
            var failures = new List<Exception>();
            foreach (var actor in actors) try
                {
                    await actor.DisposeAsync();
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            if (failures.Count != 0) throw new AggregateException(failures);
        }
    }

    internal static async Task ResourceLifetime()
    {
        await using var runtime = await AtomicsHostAccess.Create();
        Term reference;
        await using (var creator = new RuntimeNodeFoundationHostActor(runtime))
        {
            reference = await AtomicsHostAccess.Call(
                creator,
                runtime,
                AtomicsHostNames.New,
                Term.I(1),
                Nil.Value
            );
            _ = await AtomicsHostAccess.Call(
                creator,
                runtime,
                AtomicsHostNames.Put,
                reference,
                Term.I(1),
                Term.I(42)
            );
        }
        await using var reader = new RuntimeNodeFoundationHostActor(runtime);
        AtomicsHostAccess.Require((await AtomicsHostAccess.Call(
            reader,
            runtime,
            AtomicsHostNames.Get,
            reference,
            Term.I(1)
        )).Equals(Term.I(42)));
        Term restored = await reader.InvokeAsync(async context =>
        {
            Term bytes = await runtime.Modules.Call(
                context,
                AtomicsHostNames.Runtime,
                AtomicsHostNames.Encode,
                reference
            );

            return await runtime.Modules.Call(
                context,
                AtomicsHostNames.Runtime,
                AtomicsHostNames.Decode,
                bytes
            );
        });
        AtomicsHostAccess.Require(restored is ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Atomics413 } && restored.Equals(reference));
        AtomicsHostAccess.Require((await AtomicsHostAccess.Call(
            reader,
            runtime,
            AtomicsHostNames.Get,
            restored,
            Term.I(1)
        )).Equals(Term.I(42)));
        Term wrongKind = runtime.ReferenceResources.CreateBinary(new byte[] { 1 });
        bool wrongRejected = false;
        try
        {
            _ = await AtomicsHostAccess.Call(
                reader,
                runtime,
                AtomicsHostNames.Get,
                wrongKind,
                Term.I(1)
            );
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            wrongRejected = true;
        }
        AtomicsHostAccess.Require(wrongRejected);
        await using var foreign = await AtomicsHostAccess.Create();
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        bool rejected = false;
        try
        {
            _ = await AtomicsHostAccess.Call(
                other,
                foreign,
                AtomicsHostNames.Get,
                reference,
                Term.I(1)
            );
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            rejected = true;
        }
        AtomicsHostAccess.Require(rejected && runtime.AtomicsStorage413.LiveArrays == 1 && foreign.AtomicsStorage413.LiveArrays == 0);
    }

    private static IDisposable Hold(ProcessRuntime runtime, Term reference, bool invocation)
    {
        if (invocation)
        {
            object owner = typeof(ProcessRuntime).GetField(AtomicsHostNames.Owner, AtomicsHostNames.Members)!.GetValue(runtime)!;

            return (IDisposable)owner.GetType().GetMethod(AtomicsHostNames.Enter, AtomicsHostNames.Members)!.Invoke(owner, null)!;
        }
        object entry = typeof(ResourceReferenceTerm).GetProperty(AtomicsHostNames.Entry, AtomicsHostNames.Members)!.GetValue(reference)!;
        Type rootType = typeof(ProcessRuntime).Assembly.GetType(AtomicsHostNames.RootType)!;
        object root = entry.GetType().GetMethod(AtomicsHostNames.Read, AtomicsHostNames.Members)!.MakeGenericMethod(rootType).Invoke(entry, null)!;
        object array = rootType.GetProperty(AtomicsHostNames.Array, AtomicsHostNames.Members)!.GetValue(root)!;

        return (IDisposable)array.GetType().GetMethod(AtomicsHostNames.Acquire, AtomicsHostNames.Members)!.Invoke(array, null)!;
    }

    internal static async Task CloseBarriers()
    {
        foreach (bool invocation in new[] { true, false })
        {
            ProcessRuntime runtime = await AtomicsHostAccess.Create();
            IDisposable? held = null;
            Task? closing = null;
            try
            {
                Term reference;
                await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
                    reference = await AtomicsHostAccess.Call(
                        actor,
                        runtime,
                        AtomicsHostNames.New,
                        Term.I(1),
                        Nil.Value
                    );
                held = Hold(runtime, reference, invocation);
                closing = Task.Run(async () => await runtime.DisposeAsync());
                using var deadline = new CancellationTokenSource(AtomicsHostNames.Deadline);
                while (!runtime.AtomicsStorage413.Closed) await Task.Delay(1, deadline.Token);
                AtomicsHostAccess.Require(!closing.IsCompleted);
                held.Dispose();
                held = null;
                await closing.WaitAsync(AtomicsHostNames.Deadline);
                var report = runtime.AtomicsStorage413;
                AtomicsHostAccess.Require(report.Closed && report.ActiveInvocations == 0 && report.LiveArrays == 0
                    && report.OwnedNativeBytes == 0 && report.Created == report.Freed);
                GC.KeepAlive(reference);
            }
            finally
            {
                held?.Dispose();
                if (closing is not null) await closing.WaitAsync(AtomicsHostNames.Deadline);
                await runtime.DisposeAsync();
            }
        }
    }

    internal static async Task RollbackAndBinding()
    {
        await using (var runtime = new ProcessRuntime())
        {
            bool rollback = false;
            try
            {
                runtime.Modules.Apply(registry =>
                {
                    RuntimeBootstrapAtomics.Register(runtime, registry);
                    throw new InvalidOperationException(AtomicsHostNames.Rollback);
                });
            }
            catch (InvalidOperationException error) when (error.Message == AtomicsHostNames.Rollback)
            {
                rollback = true;
            }
            AtomicsHostAccess.Require(rollback && !runtime.Modules.Exports.Any(export => export.Module == AtomicsHostNames.Internal
                && export.Function == AtomicsHostNames.Constructor && export.Arity == 2));
            RuntimeBootstrapAtomics.Register(runtime, runtime.Modules);
            RuntimeBootstrapAtomics.Register(runtime, runtime.Modules);
            await using var other = new ProcessRuntime();
            bool foreign = false;
            try
            {
                RuntimeBootstrapAtomics.Register(runtime, other.Modules);
            }
            catch (ArgumentException)
            {
                foreign = true;
            }
            AtomicsHostAccess.Require(foreign && runtime.AtomicsStorage413.Created == 0);
        }
        await using (var conflict = new ProcessRuntime())
        {
            conflict.Modules.Register(
                AtomicsHostNames.Internal,
                AtomicsHostNames.Constructor,
                2,
                (_, _) => ValueTask.FromResult<Term>(Nil.Value)
            );
            bool rejected = false;
            try
            {
                RuntimeBootstrapAtomics.Register(conflict, conflict.Modules);
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            AtomicsHostAccess.Require(rejected && conflict.AtomicsStorage413.Created == 0);
        }
        await using (var runtime = await AtomicsHostAccess.Create())
        {
            typeof(RuntimeReferenceResources).GetMethod(AtomicsHostNames.Close, AtomicsHostNames.Members)!.Invoke(runtime.ReferenceResources, null);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            bool rejected = false;
            try
            {
                _ = await AtomicsHostAccess.Call(
                    actor,
                    runtime,
                    AtomicsHostNames.New,
                    Term.I(1),
                    Nil.Value
                );
            }
            catch (ObjectDisposedException)
            {
                rejected = true;
            }
            var report = runtime.AtomicsStorage413;
            AtomicsHostAccess.Require(rejected && report.Created == 1 && report.Freed == 1 && report.LiveArrays == 0 && report.OwnedNativeBytes == 0);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference Value, object Array)> Dropped(ProcessRuntime runtime, RuntimeNodeFoundationHostActor actor)
    {
        Term value = await AtomicsHostAccess.Call(
            actor,
            runtime,
            AtomicsHostNames.New,
            Term.I(1),
            Nil.Value
        );

        object backing = value.GetType().GetProperty(AtomicsHostNames.BackingRoot459, AtomicsHostNames.Members)!.GetValue(value)!;
        object array = backing.GetType().GetProperty(AtomicsHostNames.Array, AtomicsHostNames.Members)!.GetValue(backing)!;

        return (new WeakReference(value), array);
    }

    internal static async Task GcNoGuestRoots()
    {
        await using var runtime = await AtomicsHostAccess.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        (WeakReference weak, object array) = await Dropped(runtime, actor);
        // The original atomics module entered genuine BEAM execution. Its
        // physical guest header is released by guest GC while the actor lives;
        // CLR collection below is only for the independent escaped Host carrier.
        _ = await actor.InvokeAsync(async context =>
        {
            AtomicsHostAccess.Require(GuestRoots459(array) > 0);
            Term collected = await runtime.Modules.Call(
                context,
                AtomicsHostNames.Runtime,
                AtomicsHostNames.GarbageCollect459
            );
            AtomicsHostAccess.Require(collected.Equals(Term.A(ErlangBooleanAtoms.True)) && GuestRoots459(array) == 0);

            return true;
        });
        using var deadline = new CancellationTokenSource(AtomicsHostNames.Deadline);
        while (runtime.AtomicsStorage413.LiveArrays != 0)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            await Task.Delay(1, deadline.Token);
        }
        AtomicsHostAccess.Require(!weak.IsAlive && runtime.AtomicsStorage413.Created == runtime.AtomicsStorage413.Freed
            && runtime.AtomicsStorage413.OwnedNativeBytes == 0);
    }

    private static long GuestRoots459(object array)
    {
        object gate = array.GetType().GetField(AtomicsHostNames.BackingGate459, AtomicsHostNames.Members)!.GetValue(array)!;
        lock (gate)
            return (long)array.GetType().GetField(AtomicsHostNames.GuestRoots459, AtomicsHostNames.Members)!.GetValue(array)!;
    }
}
