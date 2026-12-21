using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using static Erlang.Tests.NativeResourceLifetimeAccess;
using static Erlang.Tests.NativeResourceLifetimeNames;

namespace Erlang.Tests;

// All values come from actual existing producers, never synthetic resource kinds.
internal static class SuspensionAckProfileChecks
{
    internal static Task RunAll() => RunProfiles([false, true]);

    internal static Task Run(bool owned) => RunProfiles([owned]);

    private static async Task RunProfiles(IEnumerable<bool> profiles)
    {
        var failures = new List<Exception>();
        foreach (bool owned in profiles)
            foreach (SuspensionAckFamily family in Enum.GetValues<SuspensionAckFamily>())
            {
                string label = $"{SuspensionAckProfileNames.Mode}/{(owned ? SuspensionAckProfileNames.PrivateProfile : SuspensionAckProfileNames.OrdinaryProfile)}/{family}";
                Console.WriteLine($"{SuspensionAckProfileNames.Begin} {label}");
                try
                {
                    await One(owned, family);
                    Console.WriteLine($"{SuspensionAckProfileNames.Pass} {label}");
                }
                catch (Exception error)
                {
                    Console.WriteLine($"{SuspensionAckProfileNames.Fail} {label}");
                    Console.WriteLine(error);
                    failures.Add(new InvalidOperationException(label, error));
                }
            }
        foreach (bool owned in profiles)
        {
            string label = $"{SuspensionAckProfileNames.Mode}/{(owned ? SuspensionAckProfileNames.PrivateProfile : SuspensionAckProfileNames.OrdinaryProfile)}/{nameof(PreparedMailboxReadChecks)}";
            Console.WriteLine($"{SuspensionAckProfileNames.Begin} {label}");
            try
            {
                await PreparedMailboxReadChecks.Run(owned);
                Console.WriteLine($"{SuspensionAckProfileNames.Pass} {label}");
            }
            catch (Exception error)
            {
                Console.WriteLine($"{SuspensionAckProfileNames.Fail} {label}");
                Console.WriteLine(error);
                failures.Add(new InvalidOperationException(label, error));
            }
        }
        if (failures.Count != 0) throw new AggregateException(failures);
    }

    private static async Task One(bool owned, SuspensionAckFamily family)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
        RuntimeRegexEngine411? engine = family == SuspensionAckFamily.Regex
            ? await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, RegexNativeAccess.Admission()) : null;
        PreparedBeamImage? image = family == SuspensionAckFamily.PreparedLoader
            ? runtime.Modules.PrepareBeam(BeamLiteralExportHostBytes.Image(ExternalTermFormat.Encode(Term.I(SuspensionAckProfileNames.PreparedLiteral)))) : null;
        await using var requester = new RuntimeNodeFoundationHostActor(runtime);
        ResourceReferenceTerm? source = null;
        IDisposable? host = null;
        object? backing = null;
        Task? retired = null;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var target = runtime.Spawn(async context =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(context.Cancellation);
            await context.ExecutionCheckpoint();

            return Nil.Value;
        });
        Exception? original = null;
        var cleanupFailures = new List<Exception>(SuspensionAckProfileNames.CleanupStages);
        try
        {
            await entered.Task.WaitAsync(Deadline);
            await requester.InvokeAsync(async context =>
            {
                Term produced;
                switch (family)
                {
                    case SuspensionAckFamily.Atomics:
                        object binding = Activator.CreateInstance(
                            TypeOf(SuspensionAckProfileNames.AtomicsProducer),
                            Members,
                            null,
                            [runtime, runtime.Modules],
                            null
                        )!;
                        produced = await ((ErlangFunction)Property(binding, SuspensionAckProfileNames.ProducerBody))(context, [Term.I(SuspensionAckProfileNames.AtomicLength), Term.I(SuspensionAckProfileNames.AtomicOptions)]);
                        break;
                    case SuspensionAckFamily.Counters:
                        produced = (Term)Static(
                            SuspensionAckProfileNames.CountersProducer,
                            SuspensionAckProfileNames.CreateCounters,
                            runtime,
                            Property(runtime, SuspensionAckProfileNames.CountersOwner),
                            context,
                            SuspensionAckProfileNames.CounterLength
                        )!;
                        break;
                    case SuspensionAckFamily.Regex:
                        var compiled = (TupleTerm)await engine!.CompileAsync(context, new BitString(new byte[] { SuspensionAckProfileNames.PatternByte }), Nil.Value);
                        Check(compiled.Items[SuspensionAckProfileNames.RegexResultStatus].Equals(Term.A(RegexNativeNames.Ok)));
                        produced = ((TupleTerm)compiled.Items[SuspensionAckProfileNames.RegexResultPattern]).Items[SuspensionAckProfileNames.RegexReference];
                        break;
                    case SuspensionAckFamily.BinaryProgram:
                        produced = ((TupleTerm)await (ValueTask<Term>)Static(
                            SuspensionAckProfileNames.BinaryProducer,
                            SuspensionAckProfileNames.CompileBinary,
                            context,
                            new BitString(new byte[] { SuspensionAckProfileNames.PatternByte })
                        )!).Items[SuspensionAckProfileNames.BinaryReference];
                        break;
                    default:
                        produced = runtime.ReferenceResources.CreatePrepared(image!);
                        break;
                }
                source = (ResourceReferenceTerm)produced;
                // Direct producer calls above deliberately return their real
                // independently-owned Host carrier, not an unrooted guest cell.
                Check(source.GetType().GetProperty(SuspensionAckProfileNames.Storage, Members)!.GetValue(source) is null);
                host = (IDisposable)Property(source, SuspensionAckProfileNames.Hosts[(int)family]);
                backing = Direct(runtime, source, family);
                retired = (Task)Property(backing, SuspensionAckProfileNames.Retired[(int)family]);
                using var escape = new NativeTermHostScope524(runtime);
                Term result = await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    SuspensionAckAsyncNames.Suspend,
                    target.Pid,
                    Term.List(Term.Tuple(Term.A(SuspensionAckAsyncNames.Asynchronous), source))
                );
                Check(result.Equals(Term.A(SuspensionAckAsyncNames.True)));

                return Nil.Value;
            });
            Task retirement = retired ?? throw new InvalidOperationException(nameof(SuspensionAckProfileChecks));
            uint[] expectedWords = source!.Words.ToArray();
            host!.Dispose(); // Drop the explicit producer carrier; account opaque escapes separately.
            host = null;
            FinalizeOpaqueHostEscapes();
            // Host finalizers cannot retire a still-pending real ACK graph.
            Check(!retirement.IsCompleted);
            release.TrySetResult();
            await requester.InvokeAsync(async context =>
            {
                using var escape = new NativeTermHostScope524(runtime);
                bool checkedPayload = false;
                Atom? ack = await context.ReceiveAsync(
                    message =>
                {
                    if (message is not TupleTerm { Items.Count: SuspensionAckAsyncNames.AckArity } tuple) return null;
                    Check(tuple.Items[SuspensionAckAsyncNames.StatusIndex].Equals(Term.A(SuspensionAckAsyncNames.Suspended)));
                    var actual = (ResourceReferenceTerm)tuple.Items[SuspensionAckAsyncNames.TagIndex];
                    // Opaque receive exposes an independently-owned Host copy.
                    // Dispose that exact exposed carrier after its last read;
                    // NativeTermHostScope owns a separate graph interest.
                    using var receivedHost = (IDisposable)Property(actual, SuspensionAckProfileNames.Hosts[(int)family]);
                    Check(actual.Words.SequenceEqual(expectedWords));
                    object receivedBacking = Direct(runtime, actual, family);
                    Check(ReferenceEquals(receivedBacking, backing) && !retirement.IsCompleted);
                    Read(
                        runtime,
                        actual,
                        receivedBacking,
                        family,
                        image
                    );
                    checkedPayload = true;

                    return Term.A(SuspensionAckProfileNames.CheckedAck);
                },
                    Deadline
                );
                Check(ack is not null && checkedPayload);
                await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    SuspensionAckAsyncNames.Resume,
                    target.Pid
                );

                return Nil.Value;
            });
            await target.Completion.WaitAsync(Deadline);
            ProcessContext requesterContext = await requester.Ready.WaitAsync(Deadline);
            await AwaitMailbox(requesterContext);
            await requester.InvokeAsync(context =>
            {
                Call(
                    Property(context, SuspensionAckArgumentNames.Heap),
                    SuspensionAckArgumentNames.Collect,
                    true,
                    SuspensionAckArgumentNames.FullSweep
                );

                return Task.FromResult<Term>(Nil.Value);
            });
            // The opaque BIF argument export commits its own Host wrapper.
            // Its internal DTO is now unreachable after ACK; finalize Host
            // escapes separately from actual receiver major collection above.
            FinalizeOpaqueHostEscapes();
            // This must settle before requester or VM disposal can rescue it.
            await retirement.WaitAsync(Deadline);
            if (family is SuspensionAckFamily.Atomics or SuspensionAckFamily.Counters)
                Check(Call(backing!, SuspensionAckProfileNames.AcquireArray) is null);
            else if (family == SuspensionAckFamily.Regex)
            {
                Check((bool)Property(backing!, SuspensionAckProfileNames.RegexFreed));
                Check(engine!.Report.CodesCreated == SuspensionAckProfileNames.CreatedCodeCount && engine.Report.CodesFreed == SuspensionAckProfileNames.CreatedCodeCount && engine.Report.Active == SuspensionAckProfileNames.NoActiveRegex);
                await engine.DisposeAsync();
                RegexNativeAccess.Empty(engine);
            }
            else if (family == SuspensionAckFamily.BinaryProgram) Check((bool)Property(backing!, SuspensionAckProfileNames.BinaryFreed));
            else Check((long)Property(backing!, PreparedLoaderTestNames.Bytes) == SuspensionAckProfileNames.NoLoaderBytes && !image!.IsConsumed);
        }
        catch (Exception error)
        {
            original = error;
        }
        finally
        {
            release.TrySetResult();
            try
            {
                host?.Dispose();
            }
            catch (Exception error)
            {
                cleanupFailures.Add(error);
            }
            try
            {
                await runtime.DisposeAsync();
            }
            catch (Exception error)
            {
                cleanupFailures.Add(error);
            }
            try
            {
                if (retired is not null) await retired.WaitAsync(Deadline);
            }
            catch (Exception error)
            {
                cleanupFailures.Add(error);
            }
            try
            {
                if (image is not null) await image.DisposeAsync();
            }
            catch (Exception error)
            {
                cleanupFailures.Add(error);
            }
            GC.KeepAlive(source);
        }
        if (original is not null)
        {
            if (cleanupFailures.Count != 0)
                throw new AggregateException(new[] { original! }.Concat(cleanupFailures));
            ExceptionDispatchInfo.Capture(original).Throw();
        }
        if (cleanupFailures.Count != 0) throw new AggregateException(cleanupFailures);
    }

    private static void FinalizeOpaqueHostEscapes()
    {
        // Same existing AtomicsHost413/CountersHost421 Host contract. Actual
        // guest graph leases have no finalizer and remain independently tested.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static object Direct(ProcessRuntime runtime, Term reference, SuspensionAckFamily family)
    {
        object value = Static(
            SuspensionAckProfileNames.Roots[(int)family],
            SuspensionAckProfileNames.Direct[(int)family],
            reference,
            runtime
        )!;

        return family is SuspensionAckFamily.Atomics or SuspensionAckFamily.Counters ? Property(value, SuspensionAckProfileNames.Array) : value;
    }

    private static void Read(
        ProcessRuntime runtime,
        ResourceReferenceTerm reference,
        object backing,
        SuspensionAckFamily family,
        PreparedBeamImage? image
    )
    {
        if (family is SuspensionAckFamily.Atomics or SuspensionAckFamily.Counters)
        {
            using var pin = (IDisposable)Call(backing, SuspensionAckProfileNames.AcquireArray)!;
            Check(pin is not null && (ulong)Property(Property(pin, SuspensionAckProfileNames.ArrayValue), SuspensionAckProfileNames.ArrayLength) == SuspensionAckProfileNames.ArrayElements);
        }
        else if (family == SuspensionAckFamily.Regex)
        {
            object kind = Enum.Parse(TypeOf(SuspensionAckProfileNames.RegexLeaseKind), SuspensionAckProfileNames.RegexGuestLease);
            using var pin = (IDisposable)Call(backing, SuspensionAckProfileNames.RetainRegex, kind)!;
            Check(((IReadOnlyList<uint>)Call(backing, SuspensionAckProfileNames.RegexNumbers, pin)!).SequenceEqual(reference.Words));
            Check((nint)Call(backing, SuspensionAckProfileNames.RegexPointer, pin)! != SuspensionAckProfileNames.NullNativePointer);
        }
        else if (family == SuspensionAckFamily.BinaryProgram)
        {
            using var pin = (IDisposable)Call(backing, SuspensionAckProfileNames.ReadBinary)!;
            object arena = Property(backing, SuspensionAckProfileNames.BinaryArena);
            Check((int)Property(arena, SuspensionAckProfileNames.NeedleLength) == SuspensionAckProfileNames.PatternLength && (byte)Call(arena, SuspensionAckProfileNames.ReadNeedle, SuspensionAckProfileNames.NeedleStart)! == SuspensionAckProfileNames.PatternByte);
        }
        else
        {
            using var pin = runtime.ReferenceResources.AcquirePrepared(reference);
            Check(pin is not null && ReferenceEquals(pin.Value, image) && (long)Property(backing, PreparedLoaderTestNames.Bytes) > SuspensionAckProfileNames.NoLoaderBytes);
        }
    }

    private static async Task AwaitMailbox(ProcessContext context)
    {
        object tracker = Property(context.Mailbox, SuspensionAckArgumentNames.Retirements);
        var tasks = new List<Task>();
        lock (Field(tracker, SuspensionAckArgumentNames.Gate))
            foreach (string list in new[] { SuspensionAckArgumentNames.Active, SuspensionAckArgumentNames.Failed })
                foreach (object work in (IEnumerable)Field(tracker, list))
                    tasks.Add((Task)Property(Property(work, SuspensionAckArgumentNames.Completion), SuspensionAckArgumentNames.Task));
        await Task.WhenAll(tasks).WaitAsync(Deadline);
    }

    private static Type TypeOf(string name) => typeof(ProcessRuntime).Assembly.GetType(SuspensionAckProfileNames.RuntimeNamespace + name, true)!;

    private static object Field(object value, string name) => value.GetType().GetField(name, Members)!.GetValue(value)!;

    private static object? Static(string type, string name, params object?[] arguments)
    {
        try
        {
            return TypeOf(type).GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }
}
