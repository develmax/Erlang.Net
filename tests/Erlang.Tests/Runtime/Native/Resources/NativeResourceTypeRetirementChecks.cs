using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;
using static Erlang.Tests.NativeResourceTypeRetirementNames;

namespace Erlang.Tests;

// Finite actual type-table/handle controls using the existing controlled image
// owner. These do not claim that a genuine C NIF or original OTP executed.
internal static class NativeResourceTypeRetirementChecks
{
    internal static Task RepeatedEmptyRetirement() => Run(async fixture =>
    {
        for (int iteration = 0; iteration < Repetitions; iteration++)
        {
            NativeResourcePendingImage image = fixture.Image();
            object load = fixture.Load(image);
            object type = NativeResourceMagicAccess.Open(load, ResourceName, Create).Type!;
            nint token = (nint)Property(type, Token);
            NativeResourceMagicAccess.Publish(load, image);
            Require(Counts(fixture.Runtime) == (1, 1) && Allocated(type));
            await NativeResourceMagicAccess.Retire(fixture.Runtime, image);
            Require(Counts(fixture.Runtime) == (0, 0) && !Allocated(type));
            // Check the old token immediately, before a new type can legitimately
            // reuse native allocator/token storage in another iteration.
            Require(!RegisteredToken(token));
        }
    });

    internal static Task PendingRollbackAndNewOwner() => Run(async fixture =>
    {
        NativeResourcePendingImage first = fixture.Image();
        object firstLoad = fixture.Load(first);
        object type = NativeResourceMagicAccess.Open(firstLoad, ResourceName, Create).Type!;
        NativeResourceMagicAccess.Publish(firstLoad, first);
        NativeResourcePendingImage pending = fixture.Image();
        object pendingLoad = fixture.Load(pending);
        Require(ReferenceEquals(NativeResourceMagicAccess.Open(pendingLoad, ResourceName, Takeover).Type, type));
        await NativeResourceMagicAccess.Retire(fixture.Runtime, first);
        Require(Counts(fixture.Runtime) == (1, 1) && Allocated(type));
        ((IDisposable)pendingLoad).Dispose();
        Require(Counts(fixture.Runtime) == (0, 0) && !Allocated(type));

        NativeResourcePendingImage original = fixture.Image();
        object originalLoad = fixture.Load(original);
        object taken = NativeResourceMagicAccess.Open(originalLoad, ResourceName, Create).Type!;
        NativeResourceMagicAccess.Publish(originalLoad, original);
        NativeResourcePendingImage replacement = fixture.Image();
        object replacementLoad = fixture.Load(replacement);
        Require(ReferenceEquals(NativeResourceMagicAccess.Open(replacementLoad, ResourceName, Takeover).Type, taken));
        NativeResourceMagicAccess.Publish(replacementLoad, replacement);
        await NativeResourceMagicAccess.Retire(fixture.Runtime, original);
        Require(Counts(fixture.Runtime) == (1, 1) && Allocated(taken));
        await NativeResourceMagicAccess.Retire(fixture.Runtime, replacement);
        Require(Counts(fixture.Runtime) == (0, 0) && !Allocated(taken));
    });

    internal static Task HeldPayloadAndInvocation() => Run(async fixture =>
    {
        NativeResourcePendingImage image = fixture.Image();
        object load = fixture.Load(image);
        object type = NativeResourceMagicAccess.Open(load, ResourceName, Create).Type!;
        NativeResourceMagicAccess.Publish(load, image);
        object payload = Call(
            Property(fixture.Runtime, Domain),
            NativeResourceLogicalNames.Allocate,
            type,
            (nuint)PayloadBytes
        )!;
        IDisposable payloadRelease = fixture.Track(() => Call(payload, NativeResourceLogicalNames.Release));
        await ((Task)Call(fixture.Runtime.Modules, NativeResourceLogicalNames.Retire, image.Image)!).WaitAsync(Deadline);
        Require(Counts(fixture.Runtime) == (1, 1) && Allocated(type));
        payloadRelease.Dispose();
        await ((Task)Property(payload, NativeResourceLogicalNames.Retired)).WaitAsync(Deadline);
        Require(Counts(fixture.Runtime) == (0, 0) && !Allocated(type));

        NativeResourcePendingImage active = fixture.Image();
        object activeLoad = fixture.Load(active);
        object empty = NativeResourceMagicAccess.Open(activeLoad, ResourceName, Create).Type!;
        NativeResourceMagicAccess.Publish(activeLoad, active);
        var pin = (IDisposable)Call(active.Bindings, PhysicalPin, (object?)null)!;
        IDisposable release = fixture.Track(pin.Dispose);
        Task retirement = (Task)Call(active.Bindings, BindingsRetire)!;
        Require(!retirement.IsCompleted && !active.Owner.Disposed);
        // Only the empty type token can disappear. The independent physical
        // invocation/image pin must still prevent native-owner disposal.
        Require(Counts(fixture.Runtime) == (0, 0) && !Allocated(empty));
        release.Dispose();
        await retirement.WaitAsync(Deadline);
        Require(active.Owner.Disposed);
    });

    private static (int DomainTypes, int RegistryTypes) Counts(ProcessRuntime runtime)
    {
        object domain = Property(runtime, Domain);
        int owned;
        lock (Field(domain, Gate))
            owned = ((IList)Field(domain, Types)).Count;
        Type registry = typeof(ProcessRuntime).Assembly.GetType(RegistryType, true)!;
        int registered;
        lock (StaticField(registry, Gate))
            registered = ((IDictionary)StaticField(registry, Types)).Values.Cast<object>()
                .Count(type => ReferenceEquals(Property(type, NativeResourceTypeRetirementNames.Runtime), runtime));

        return (owned, registered);
    }

    private static bool Allocated(object type)
    {
        lock (Field(type, Gate))
            return ((GCHandle)Field(type, Handle)).IsAllocated;
    }

    private static bool RegisteredToken(nint token)
    {
        Type registry = typeof(ProcessRuntime).Assembly.GetType(RegistryType, true)!;
        lock (StaticField(registry, Gate))
            return ((IDictionary)StaticField(registry, Types)).Contains(token);
    }

    private static object Field(object value, string name)
        => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value)!;

    private static object StaticField(Type type, string name)
        => type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static async Task Run(Func<Fixture, Task> body)
    {
        var fixture = new Fixture();
        var errors = new List<Exception>();
        try
        {
            await body(fixture);
        }
        catch (Exception error)
        {
            errors.Add(error);
        }
        finally
        {
            await fixture.Cleanup(errors);
        }
        if (errors.Count == 1)
            ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors.Count > 1)
            throw new AggregateException(CleanupFailure, errors);
    }

    private sealed class Fixture
    {
        internal ProcessRuntime Runtime { get; } = OwnedGuestRuntimeFactory.Create();
        private readonly List<NativeResourcePendingImage> images = new();
        private readonly List<IDisposable> loads = new();
        private readonly List<IDisposable> releases = new();

        internal NativeResourcePendingImage Image()
        {
            images.EnsureCapacity(checked(images.Count + 1));
            var image = NativeResourceMagicAccess.Pending(Runtime);
            images.Add(image);

            return image;
        }

        internal object Load(NativeResourcePendingImage image)
        {
            loads.EnsureCapacity(checked(loads.Count + 1));
            object load = NativeResourceMagicAccess.Begin(Runtime, image);
            loads.Add((IDisposable)load);

            return load;
        }

        internal IDisposable Track(Action release)
        {
            var once = new Once(release);
            releases.Add(once);

            return once;
        }

        internal async Task Cleanup(List<Exception> errors)
        {
            foreach (IDisposable release in releases)
            {
                try
                {
                    release.Dispose();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }
            foreach (IDisposable load in loads)
            {
                try
                {
                    load.Dispose();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }
            foreach (NativeResourcePendingImage image in images)
            {
                try
                {
                    ((IDisposable)image.Reservation).Dispose();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
                try
                {
                    await ((Task)Call(image.Bindings, BindingsRetire)!).WaitAsync(Deadline);
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
                try
                {
                    await image.Owner.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }
            try
            {
                await Runtime.DisposeAsync().AsTask().WaitAsync(Deadline);
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }
    }

    private sealed class Once(Action release) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
                release();
        }
    }
}
