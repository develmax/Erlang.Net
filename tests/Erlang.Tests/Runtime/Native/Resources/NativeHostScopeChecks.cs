using System.Runtime.InteropServices;
using static Erlang.Tests.NativeHostScopeNames;
using static Erlang.Tests.NativeHostScopeAccess;

namespace Erlang.Tests;

internal static class NativeHostScopeChecks
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destructor(nint environment, nint payload);

    // Finite real NativeMemory/lease/export control, not a DSO or OTP golden.
    // Each worker owns its environment; only the ambient PUBLIC host scope is shared.
    internal static async Task ParallelExports()
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create(false);
        var provider = NativeResourceLifetimeAccess.Provider(runtime);
        var payloads = new object[Workers];
        var binaries = new BitString[Workers];
        var threads = new Thread[Workers];
        var failures = new Exception?[Workers];
        var exports = new int[Workers];
        var destroyed = new int[Workers];
        var nativeReleased = new bool[Workers];
        int baseline = Environments;
        Destructor destructor = (_, payload) => Interlocked.Increment(ref destroyed[Marshal.ReadByte(payload)]);
        nint callback = Marshal.GetFunctionPointerForDelegate(destructor);
        using var barrier = new Barrier(Workers);
        using var cancellation = new CancellationTokenSource();
        var scope = new NativeTermHostScope524(runtime);
        Exception? failure = null;
        Task? retiring = null;
        try
        {
            for (int index = 0; index < Workers; index++)
            {
                payloads[index] = NativeResourceLifetimeAccess.Allocate(runtime, provider.Provider, callback);
                Marshal.WriteByte((nint)NativeResourceLifetimeAccess.Property(payloads[index], Pointer), (byte)index);
                binaries[index] = NativeResourceLifetimeAccess.Binary(runtime, payloads[index]);
            }
            for (int index = 0; index < Workers; index++)
            {
                int worker = index;
                ExecutionContext captured = ExecutionContext.Capture()!;
                threads[index] = new Thread(() => ExecutionContext.Run(
                    captured,
                    _ =>
                {
                    try
                    {
                        using IDisposable environment = NativeHostScopeAccess.Environment(runtime, provider.Provider);
                        nuint handle = (nuint)NativeResourceLifetimeAccess.Call(environment, Add, binaries[worker])!;
                        for (int iteration = 0; iteration < ExportsPerWorker; iteration++)
                        {
                            cancellation.Token.ThrowIfCancellationRequested();
                            if (iteration % Batch == 0) NativeHostScopeAccess.Check(barrier.SignalAndWait(Deadline, cancellation.Token));
                            Term exported = (Term)NativeResourceLifetimeAccess.Call(environment, Export, handle)!;
                            NativeHostScopeAccess.Check(exported is BitString bytes && bytes.ToArray()[0] == worker);
                            exports[worker]++;
                        }
                    }
                    catch (Exception error)
                    {
                        failures[worker] = error;
                        cancellation.Cancel();
                    }
                },
                    null
                ))
                { IsBackground = true };
                threads[index].Start();
            }
            foreach (Thread thread in threads) NativeHostScopeAccess.Check(thread.Join(Deadline));
            if (failures.Any(error => error is not null)) throw new AggregateException(failures.OfType<Exception>());
            NativeHostScopeAccess.Check(Environments == baseline && exports.All(count => count == ExportsPerWorker));
            // The actual lease list AND actual magic-binary refcount must account
            // for every completed export after all environment roots are released.
            NativeHostScopeAccess.Check(ScopeRoots(scope) == Workers * ExportsPerWorker);
            for (int index = 0; index < Workers; index++)
            {
                NativeHostScopeAccess.Check(PayloadRoots(payloads[index]) == ExportsPerWorker);
                NativeHostScopeAccess.Check(PhysicalReferences(payloads[index]) == ExportsPerWorker + 1);
                NativeResourceLifetimeAccess.Call(payloads[index], "ReleaseNative524");
                nativeReleased[index] = true;
                NativeHostScopeAccess.Check(PhysicalReferences(payloads[index]) == ExportsPerWorker);
            }
            retiring = (Task)NativeResourceLifetimeAccess.Call(provider.Bindings, "RetireAsync")!;
            NativeHostScopeAccess.Check(!retiring.IsCompleted && !provider.Owner.Disposed && destroyed.All(count => count == 0));
            scope.Dispose();
            foreach (object payload in payloads)
                await ((Task)NativeResourceLifetimeAccess.Property(payload, "Retired524")).WaitAsync(Deadline);
            await retiring.WaitAsync(Deadline);
            NativeHostScopeAccess.Check(destroyed.All(count => count == 1) && provider.Owner.Disposed && Environments == baseline);
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            // A red old implementation can lose an admitted lease from its list.
            // Drain ONLY this test's isolated leaked real roots after preserving
            // failure, so a detected leak cannot hang runtime disposal or pass.
            cancellation.Cancel();
            foreach (Thread? thread in threads)
                if (thread is { IsAlive: true } && !thread.Join(Deadline))
                    failure = Combine(failure, new TimeoutException(Failure));
            try
            {
                scope.Dispose();
            }
            catch (Exception error)
            {
                failure = Combine(failure, error);
            }
            for (int index = 0; index < Workers; index++)
            {
                if (payloads[index] is not { } payload) continue;
                try
                {
                    if (!nativeReleased[index])
                    {
                        NativeResourceLifetimeAccess.Call(payload, "ReleaseNative524");
                        nativeReleased[index] = true;
                    }
                    long leaked = PayloadRoots(payload);
                    if (leaked != 0) failure = Combine(failure, new InvalidOperationException(Failure));
                    for (long root = 0; root < leaked; root++) NativeResourceLifetimeAccess.Call(payload, "ReleaseRoot524");
                    await ((Task)NativeResourceLifetimeAccess.Property(payload, "Retired524")).WaitAsync(Deadline);
                }
                catch (Exception error)
                {
                    failure = Combine(failure, error);
                }
            }
            try
            {
                await ((Task)NativeResourceLifetimeAccess.Call(provider.Bindings, "RetireAsync")!).WaitAsync(Deadline);
            }
            catch (Exception error)
            {
                failure = Combine(failure, error);
            }
            GC.KeepAlive(destructor);
        }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static Exception Combine(Exception? first, Exception second)
        => first is null ? second : new AggregateException(first, second);
}
