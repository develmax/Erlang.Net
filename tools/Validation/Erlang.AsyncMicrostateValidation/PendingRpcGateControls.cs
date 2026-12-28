using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json;
using Erlang.Tests;

namespace Erlang.Validation.AsyncMicrostates;

internal static class PendingRpcGateControls
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static object Field(object owner, string name)
        => owner.GetType().GetField(name, Members)!.GetValue(owner)!;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(AsyncGateControlNames.FailurePrefix + message);
    }

    private static IEnumerable<Exception> Leaves(Exception error)
        => error is AggregateException aggregate
            ? aggregate.InnerExceptions.SelectMany(Leaves)
            : new[] { error };

    private static bool ActualClosedOrigin(Exception error)
    {
        if (error is not IOException || error.Message != DriverParentWireNames.Closed) return false;

        return new StackTrace(error).GetFrames().Any(frame =>
        {
            Type? owner = frame.GetMethod()?.DeclaringType;

            string? method = frame.GetMethod()?.Name;

            return owner?.DeclaringType == typeof(RuntimeDriverFrontend)
                && (owner.Name.StartsWith(AsyncGateControlNames.CloseMethod, StringComparison.Ordinal)
                    || owner.Name.StartsWith(AsyncGateControlNames.SuperviseMethod, StringComparison.Ordinal))
                || owner == typeof(RuntimeDriverFrontend)
                && (method == AsyncGateControlNames.FrontendWaitMethod
                    || method == AsyncGateControlNames.FrontendSuperviseMethod);
        });
    }

    // Capture the real port while the correlated response is held and
    // before the only intentional kill. Stacks from Task exceptions can
    // identify the waiter (CloseRows), not the producer of the fault.
    private static Func<IOException?> RetainPort(RuntimeDriverFrontend frontend, Term port)
    {
        object gate = Field(frontend, AsyncChildRollbackNames.GateField);
        var registry = (NativeDriverPortRegistry)Field(frontend, AsyncChildRollbackNames.RegistryField);
        var native = (Dictionary<ErlDriverPortIdentity, NativeDriverPortRow>)Field(
            registry,
            AsyncChildRollbackNames.NativeRowsField
        );
        NativeDriverPortRow row;
        lock (gate)
        {
            row = native.Values.Single(r => r.Identity.Equals(port));
            Require(
                row.OpenResultKnown && row.OpenSucceeded && !row.Closing && !row.PhysicallyStopped
                && !row.Closed1311.Task.IsCompleted && !row.Stopped.Task.IsCompleted,
                AsyncGateControlNames.OpenPort
            );
        }

        // ChildPhysicallySettled publishes the same instance to both
        // tasks after child exit. A native ACK always releases the driver
        // reference, even when normal logical or physical close fails.
        return () =>
        {
            lock (gate)
            {
                if (!row.Closing || !row.PhysicallyStopped || row.NativeReferenceReleased
                    || row.LogicalStopReceived1311 || row.LogicalClosePublished1311
                    || native.ContainsKey(row.Native) || row.Links.Count != 0
                    || row.Closed1311.Task.Exception?.InnerExceptions is not [IOException failure]
                    || row.Stopped.Task.Exception?.InnerExceptions is not [Exception stopped]
                    || !ReferenceEquals(failure, stopped) || failure.InnerException is not null
                    || failure.Message != DriverParentWireNames.Closed)
                    return null;

                return failure;
            }
        };
    }

    internal static async Task<object> Run(JsonElement input, string mode)
    {
        if (mode is not (AsyncGateControlNames.Unarmed or AsyncGateControlNames.WrongOperation
            or AsyncGateControlNames.DisposeBefore or AsyncGateControlNames.DuplicateRelease
            or AsyncGateControlNames.ChildDeath)) throw new ArgumentOutOfRangeException(nameof(mode));
        bool death = mode == AsyncGateControlNames.ChildDeath;
        using var responseGate = new ErlDriverHostResponseGate(
            ErlDriverHostOperation.AsyncAccountingCapture1151,
            mode != AsyncGateControlNames.Unarmed
        );
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? controller = null;
        RuntimeDriverFrontend? frontend = null;
        ErlDriverHostChild? child = null;
        Term? port = null;
        Task<Term>? original = null;
        RuntimeMicrostateOperation? producer = null;
        ErlDriverHostResponseWitness? envelope = null;
        Exception? primary = null, operationFailure = null, pendingFailure = null;
        var cleanupFailures = new List<Exception>();
        var expectedFailures = new List<string>();
        var expectedLeaves = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        bool actualKillIssued = false, joinedBeforeManualRelease = false;
        Func<IOException?>? retainedPort = null;
        int childPid = 0, actualCompletionContinuations = 0;
        string? childImageSha256 = null;
        string? wrongReplyType = null, wrongReplyEtf = null, wrongReplyBytesSha256 = null;
        long[]? wrongReplyFields = null;

        void CaptureKnownFailures()
        {
            if (child is null) return;
            if (Field(child.Peer, AsyncGateControlNames.PeerFailureField) is Exception peerFailure)
                foreach (Exception leaf in Leaves(peerFailure)) expectedLeaves.Add(leaf);
            if (Field(frontend!, AsyncGateControlNames.FatalField) is Exception fatal)
                foreach (Exception leaf in Leaves(fatal))
                    if (ActualClosedOrigin(leaf)
                        || leaf is IOException && leaf.Message == DriverParentWireNames.Closed
                        && leaf.InnerException is null && child.Peer.Completion.IsCompleted)
                        expectedLeaves.Add(leaf);
            if (child.Completion.Exception is { } childFailure)
                foreach (Exception leaf in Leaves(childFailure))
                    if (leaf is IOException && leaf.Message == ErlDriverHostNames.UnexpectedExit)
                        expectedLeaves.Add(leaf);
        }

        bool ExpectedTransport(Exception error)
        {
            if (!death || !actualKillIssued || child is null || !child.PhysicalExit.IsCompletedSuccessfully) return false;
            CaptureKnownFailures();
            if (error is AggregateException aggregate)
                return aggregate.InnerExceptions.Count != 0 && aggregate.InnerExceptions.All(ExpectedTransport);
            if (expectedLeaves.Contains(error) || ActualClosedOrigin(error)) return true;
            if (error is IOException && error.Message == ErlDriverHostNames.Closed
                && error.InnerException is { } actualPeerFailure && ExpectedTransport(actualPeerFailure))
            {
                return new StackTrace(error).GetFrames().Any(frame =>
                    frame.GetMethod()?.DeclaringType == typeof(ErlDriverHostPeer)
                    && frame.GetMethod()?.Name == AsyncGateControlNames.PeerClosedMethod);
            }

            return error is IOException && error.Message == DriverParentWireNames.Closed
                && error.InnerException is { } inner && ExpectedTransport(inner);
        }

        IOException? ReclaimedPort()
        {
            if (!death || !actualKillIssued || !joinedBeforeManualRelease || child is null
                || !child.PhysicalExit.IsCompletedSuccessfully || !child.PhysicalCleanup.IsCompletedSuccessfully)
                return null;

            return retainedPort?.Invoke();
        }

        bool ExpectedRetirement(Exception error)
        {
            if (error is AggregateException group)
                return group.InnerExceptions.Count != 0 && group.InnerExceptions.All(ExpectedRetirement);

            return ReferenceEquals(error, ReclaimedPort()) || ExpectedTransport(error);
        }

        async Task Join(Func<Task> action, bool retirement = false)
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                bool expected = false;
                try
                {
                    expected = retirement ? ExpectedRetirement(error) : ExpectedTransport(error);
                }
                catch (Exception classifier)
                {
                    cleanupFailures.Add(new AggregateException(error, classifier));

                    return;
                }
                if (expected) expectedFailures.Add(error.ToString());
                else cleanupFailures.Add(error);
            }
        }

        try
        {
            runtime = new ProcessRuntime(RemoteMsaccNegativeNames.NormalWorkers);
            ProcessRuntime actual = runtime;
            string manifest = input.GetProperty(RemoteMsaccNegativeNames.PackageManifestProperty).GetString()!;
            var options = new RuntimeDriverFrontendOptions(
                manifest,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(manifest))),
                asyncThreads: AsyncGateControlNames.AsyncWorkers
            );
            await RuntimeBootstrapDriverFrontend.Register(
                actual,
                actual.Modules,
                options.Bind(actual, CancellationToken.None),
                CancellationToken.None,
                responseGate
            );
            frontend = (RuntimeDriverFrontend)Field(actual, RemoteMsaccNegativeNames.FrontendField);
            child = (ErlDriverHostChild)Field(frontend, RemoteMsaccNegativeNames.FrontendChildField);
            var process = (Process)Field(child, AsyncGateControlNames.ChildProcessField);
            string childImage = Path.Combine(Path.GetDirectoryName(manifest)!, AsyncGateControlNames.ChildExecutable);
            Require(
                !process.HasExited && process.Id != Environment.ProcessId
                && string.Equals(process.MainModule!.FileName, childImage, StringComparison.OrdinalIgnoreCase),
                AsyncGateControlNames.ChildIdentity
            );
            childPid = process.Id;
            childImageSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(childImage)));
            await actual.InitializeModulesAsync(registry => RuntimeNativePrimitiveProviders.RegisterCatalog(actual, registry));
            await PreparedBeamFixtureScope.RunAsync(
                actual,
                (registry, scope) =>
            {
                var dependencies = new BeamDependencySelection(new[]
                {
                    RemoteMsaccNegativeNames.ErlangModule, RemoteMsaccNegativeNames.ErtsInternalModule,
                    RemoteMsaccNegativeNames.DdllModule, RemoteMsaccNegativeNames.ListsModule,
                    RemoteMsaccNegativeNames.MapsModule, RemoteMsaccNegativeNames.BinaryModule,
                    RemoteMsaccNegativeNames.ObserverModule, RemoteMsaccNegativeNames.FileModule,
                    RemoteMsaccNegativeNames.IoLibraryModule, RemoteMsaccNegativeNames.StringModule,
                    RemoteMsaccNegativeNames.InitModule, RemoteMsaccNegativeNames.IoModule
                });
                var ddll = scope.Prepare(() => registry.PrepareBeam(
                    File.ReadAllBytes(input.GetProperty(RemoteMsaccNegativeNames.DdllBeamProperty).GetString()!), dependencies));
                var observer = scope.Prepare(() => registry.PrepareBeam(
                    File.ReadAllBytes(input.GetProperty(RemoteMsaccNegativeNames.ObserverBeamProperty).GetString()!), dependencies));

                return ValueTask.FromResult<Action<ModuleRegistry>>(r => Require(
                    r.PublishPreparedBeam(ddll, observer).Status == BeamPublicationStatus.Published,
                    RemoteMsaccNegativeNames.SourcePublicationAssertion
                ));
            }
            );
            controller = new RuntimeNodeFoundationHostActor(actual);
            await controller.Ready.WaitAsync(RemoteMsaccNegativeNames.Deadline);
            Require(
                (await controller.InvokeAsync(async context => await actual.Modules.Call(
                    context,
                    RemoteMsaccNegativeNames.DdllModule,
                    RemoteMsaccNegativeNames.LoadDriverFunction,
                    Term.String(input.GetProperty(RemoteMsaccNegativeNames.DriverDirectoryProperty).GetString()!),
                    Term.String(RemoteMsaccNegativeNames.Driver)
                ))).Equals(Term.A(RemoteMsaccNegativeNames.OkAtom)),
                RemoteMsaccNegativeNames.FixtureLoadAssertion
            );
            port = await controller.InvokeAsync(async context => await actual.Modules.Call(
                context,
                RemoteMsaccNegativeNames.ErlangModule,
                RemoteMsaccNegativeNames.OpenPortFunction,
                Term.Tuple(Term.A(RemoteMsaccNegativeNames.SpawnDriverAtom), Term.String(RemoteMsaccNegativeNames.Driver)),
                Cons.From(new[] { Term.A(RemoteMsaccNegativeNames.BinaryModule) })
            ));

            Task<Term> PublicFlag() => controller.InvokeAsync(async context => await actual.Modules.Call(
                context,
                RemoteMsaccNegativeNames.ErlangModule,
                RemoteMsaccNegativeNames.SystemFlagFunction,
                Term.A(RemoteMsaccNegativeNames.Selector),
                Term.A(RemoteMsaccNegativeNames.TrueAtom)
            ));

            if (mode == AsyncGateControlNames.DisposeBefore) responseGate.Dispose();
            if (mode == AsyncGateControlNames.WrongOperation)
            {
                Term value = await controller.InvokeAsync(async context => await actual.Modules.Call(
                    context,
                    RemoteMsaccNegativeNames.ErlangModule,
                    RemoteMsaccNegativeNames.PortControlFunction,
                    port!,
                    Term.I(RemoteMsaccNegativeNames.SnapshotCommand),
                    Term.String(RemoteMsaccNegativeNames.EmptyControlData)
                )).WaitAsync(RemoteMsaccNegativeNames.Deadline);
                wrongReplyType = value.GetType().FullName;
                wrongReplyEtf = Convert.ToBase64String(ExternalTermFormat.Encode(value));
                byte[] bytes = value is BitString bits ? bits.ToArray()
                    : Cons.Items(value).Select(item => checked((byte)((Integer)item).Value)).ToArray();
                wrongReplyBytesSha256 = Convert.ToHexString(SHA256.HashData(bytes));
                wrongReplyFields = System.Text.Encoding.ASCII.GetString(bytes).Split(',')
                    .Select(part => long.Parse(part, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Require(wrongReplyFields.SequenceEqual(new long[] { 0, 0, 0, 0, 1, 0, 0, 0, 0 }),
                    AsyncGateControlNames.WrongReplyShape);
                Require(!responseGate.Reached.IsCompleted, AsyncGateControlNames.NoMarker);
            }
            else
            {
                original = PublicFlag();
                if (mode is AsyncGateControlNames.Unarmed or AsyncGateControlNames.DisposeBefore)
                {
                    Require(
                        (await original.WaitAsync(RemoteMsaccNegativeNames.Deadline)).Equals(
                        Term.A(ErlangBooleanAtoms.False)),
                        AsyncGateControlNames.PublicSuccess
                    );
                    Require(!responseGate.Reached.IsCompletedSuccessfully, AsyncGateControlNames.NoMarker);
                    if (mode == AsyncGateControlNames.Unarmed)
                        Require(!responseGate.Reached.IsCompleted, AsyncGateControlNames.NoMarker);
                    else Require(responseGate.Reached.IsFaulted, AsyncGateControlNames.NoMarker);
                }
                else
                {
                    envelope = await responseGate.Reached.WaitAsync(RemoteMsaccNegativeNames.Deadline);
                    Require(
                        envelope.Operation == ErlDriverHostOperation.AsyncAccountingCapture1151
                        && !envelope.PendingCompletion.IsCompleted && !original.IsCompleted,
                        AsyncGateControlNames.Marker
                    );
                    ProcessContext requester = await controller.Ready;
                    lock (Field(actual, RemoteMsaccNegativeNames.RuntimeGateField)!)
                    {
                        var traps = (IDictionary)Field(actual, RemoteMsaccNegativeNames.TrapRequestsField)!;
                        foreach (StatisticsTrapRequest trap in (IEnumerable)traps[requester]!)
                        {
                            var abort = (Action<Exception>?)Field(trap, RemoteMsaccNegativeNames.AbortPreparationField);
                            if (abort?.Target is RuntimeMicrostateOperation operation
                                && ReferenceEquals(trap.PhysicalCompletion, operation.Completion)) producer = operation;
                        }
                    }
                    Require(producer is { CaptureTask.IsCompleted: false }, AsyncGateControlNames.Owner);
                    Task continuation = envelope.PendingCompletion.ContinueWith(
                        _ => Interlocked.Increment(ref actualCompletionContinuations),
                        CancellationToken.None,
                        TaskContinuationOptions.None,
                        TaskScheduler.Default
                    );
                    if (death)
                    {
                        // Exact Process instance was admitted from this frontend and image above.
                        Require(!process.HasExited && process.Id == childPid,
                            AsyncGateControlNames.ChildIdentity);
                        retainedPort = RetainPort(frontend, port);
                        actualKillIssued = true;
                        process.Kill(entireProcessTree: true);
                        await child.PhysicalExit.WaitAsync(RemoteMsaccNegativeNames.Deadline);
                        try
                        {
                            await envelope.PendingCompletion.WaitAsync(RemoteMsaccNegativeNames.Deadline);
                        }
                        catch (Exception error)
                        {
                            pendingFailure = error;
                        }
                        Require(
                            pendingFailure is not null && envelope.PendingCompletion.IsFaulted
                            && ExpectedTransport(pendingFailure!),
                            AsyncGateControlNames.PendingFailure
                        );
                        try
                        {
                            _ = await original.WaitAsync(RemoteMsaccNegativeNames.Deadline);
                        }
                        catch (Exception error)
                        {
                            operationFailure = error;
                        }
                        Require(operationFailure is not null && ExpectedTransport(operationFailure!),
                            AsyncGateControlNames.PendingFailure);
                        await Join(() => producer!.Completion.WaitAsync(RemoteMsaccNegativeNames.Deadline));
                        joinedBeforeManualRelease = true;
                    }
                    else
                    {
                        responseGate.Release();
                        responseGate.Release();
                        Require(
                            (await original.WaitAsync(RemoteMsaccNegativeNames.Deadline)).Equals(
                            Term.A(ErlangBooleanAtoms.False)),
                            AsyncGateControlNames.PublicSuccess
                        );
                        await producer!.Completion.WaitAsync(RemoteMsaccNegativeNames.Deadline);
                    }
                    await continuation.WaitAsync(RemoteMsaccNegativeNames.Deadline);
                    Require(actualCompletionContinuations == 1 && envelope.PendingCompletion.IsCompleted,
                        AsyncGateControlNames.FinalDrain);
                }
            }
        }
        catch (Exception error)
        {
            primary = error;
        }
        finally
        {
            responseGate.Release();
            responseGate.Dispose();
            if (original is not null) await Join(async () =>
 {
     _ = await original.WaitAsync(RemoteMsaccNegativeNames.Deadline);
 });
            if (producer is not null) await Join(() => producer.Completion.WaitAsync(RemoteMsaccNegativeNames.Deadline));
            if (runtime is not null)
                await Join(() => runtime.DisposeAsync().AsTask().WaitAsync(RemoteMsaccNegativeNames.Deadline), retirement: true);
            if (child is not null)
            {
                await Join(() => child.PhysicalExit.WaitAsync(RemoteMsaccNegativeNames.Deadline));
                await Join(() => child.PhysicalCleanup.WaitAsync(RemoteMsaccNegativeNames.Deadline));
            }
            if (controller is not null)
                await Join(() => controller.DisposeAsync().AsTask().WaitAsync(RemoteMsaccNegativeNames.Deadline), retirement: true);
        }
        if (primary is not null || cleanupFailures.Count != 0)
        {
            var failures = new List<Exception>();
            if (primary is not null) failures.Add(primary);
            failures.AddRange(cleanupFailures);
            if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
            throw new AggregateException(failures);
        }
        Require(
            child is not null && child.PhysicalExit.IsCompletedSuccessfully
            && child.PhysicalCleanup.IsCompletedSuccessfully && runtime is not null && frontend is not null,
            AsyncGateControlNames.FinalDrain
        );
        lock (Field(runtime!, RemoteMsaccNegativeNames.RuntimeGateField)!)
            Require(
                (int)Field(frontend!, AsyncGateControlNames.FrontendLeaseCountField)! == 0
                && (((IDictionary?)Field(runtime!, RemoteMsaccNegativeNames.TrapRequestsField))?.Count ?? 0) == 0,
                AsyncGateControlNames.FinalDrain
            );

        IOException? reclamation = null;
        if (death)
        {
            // Exercise the actual fault on both schedules, even if CloseRows
            // did not have to await the stopped task. Never accept a new
            // exception by message or use this proof for the original RPC.
            reclamation = ReclaimedPort() ?? throw new InvalidOperationException(AsyncGateControlNames.Reclamation);
            var unrelated = new IOException(DriverParentWireNames.Closed);
            Require(
                !ExpectedTransport(reclamation) && ExpectedRetirement(reclamation)
                && !ExpectedRetirement(unrelated)
                && !ExpectedRetirement(new AggregateException(reclamation, unrelated))
                && !ExpectedRetirement(new AggregateException())
                && ExpectedRetirement(new AggregateException(pendingFailure!, reclamation)),
                AsyncGateControlNames.Reclamation
            );
        }

        return new
        {
            Passed = true,
            Mode = mode,
            ChildPid = childPid,
            ChildImageSha256 = childImageSha256,
            WrongOperationReplyType = wrongReplyType,
            WrongOperationReplyEtf = wrongReplyEtf,
            WrongOperationReplyBytesSha256 = wrongReplyBytesSha256,
            WrongOperationNativeFields = wrongReplyFields,
            ActualKillIssued = actualKillIssued,
            OriginalPendingFault = pendingFailure?.ToString(),
            OriginalPublicFault = operationFailure?.ToString(),
            OriginalTaskJoinedBeforeManualRelease = joinedBeforeManualRelease,
            ActualPendingCompletionContinuations = actualCompletionContinuations,
            ReachedActualResponse = envelope is not null,
            ExpectedOwnedTransportFailures = expectedFailures.ToArray(),
            PortReclamationFault = reclamation?.ToString(),
            PortReclamationVerified = reclamation is not null,
            ChildPhysicalExit = child!.PhysicalExit.IsCompletedSuccessfully,
            ChildPhysicalCleanup = child.PhysicalCleanup.IsCompletedSuccessfully,
            Scope = AsyncGateControlNames.FaultScope
        };
    }
}
