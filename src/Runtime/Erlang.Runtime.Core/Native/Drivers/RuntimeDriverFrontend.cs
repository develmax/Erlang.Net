namespace Erlang;

// One actual runtime owns one authenticated native child. No default public
// registration occurs here. The explicit bootstrap publisher admits bodies
// only after Initialize has completed against the configured, verified package.
internal sealed partial class RuntimeDriverFrontend
{
    private readonly ProcessRuntime runtime;
    private readonly object gate;
    private readonly DriverFrontendConfiguration configuration;
    private readonly ErlDriverHostChild child;
    private readonly DriverDispatcherLease dispatcher;
    private readonly RuntimeOsEnvironmentDriverLease environment;
    private readonly DriverParentActorHandles actors;
    private readonly DriverParentPeerTransport transport;
    private readonly RuntimeDdllParent drivers;
    private readonly NativeDriverPortRegistry ports;
    private readonly DriverParentMonitors monitors;
    private readonly ErlDriverPrimitiveParent primitives;
    private readonly ErlDriverPortTaskParent tasks;
    private readonly TaskCompletionSource retirementRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task retirement;
    private bool ready;
    private bool closing;
    private Task supervision = Task.CompletedTask;
    private Exception? fatal;

    internal bool RetirementCompletedSuccessfully => retirement.IsCompletedSuccessfully;

    internal void RequireReady()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            if (!ready) throw new InvalidOperationException(DriverParentWireNames.Invalid);
        }
    }

    internal Task ProcessTerminated(
        ProcessContext context,
        Term reason,
        RuntimeProcessPayload? reason641 = null
    )
    {
        var work = new List<Task>();
        try
        {
            monitors.ProcessTerminated(context.Self);
        }
        catch (Exception failure)
        {
            work.Add(Task.FromException(failure));
        }
        try
        {
            work.Add(drivers.ProcessTerminated(context.Self));
        }
        catch (Exception failure)
        {
            work.Add(Task.FromException(failure));
        }
        try
        {
            work.Add(ports.OwnerTerminated(
                context.Self,
                reason,
                transport,
                reason641
            ));
        }
        catch (Exception failure)
        {
            work.Add(Task.FromException(failure));
        }

        return Task.WhenAll(work);
    }

    private RuntimeDriverFrontend(
        ProcessRuntime runtime,
        object gate,
        DriverFrontendConfiguration configuration,
        ErlDriverHostChild child,
        DriverDispatcherLease dispatcher,
        RuntimeOsEnvironmentDriverLease environment
    )
    {
        this.runtime = runtime;
        this.gate = gate;
        this.configuration = configuration;
        this.child = child;
        this.dispatcher = dispatcher;
        this.environment = environment;
        actors = new();
        transport = new(
            runtime,
            child.Peer,
            actors,
            dispatcher
        );
        NativeDriverPortRegistry? actualPorts = null;
        drivers = new(
            runtime,
            gate,
            transport,
            row => actualPorts!.KillDriver(row, transport)
        );
        ports = actualPorts = new(
            runtime,
            gate,
            drivers,
            dispatcher
        );
        ports.BindFailure(RecordFailure);
        transport.BindPortDispatcher(ports.Dispatch);
        monitors = new(
            runtime,
            gate,
            actors,
            child.Peer,
            ports
        );
        primitives = new(new ErlDriverRuntimePrimitiveHost(runtime, configuration.SystemInfo, environment));
        tasks = new(child.Peer, ports);
        bool suppress = !ExecutionContext.IsFlowSuppressed();
        AsyncFlowControl flow = default;
        try
        {
            if (suppress) flow = ExecutionContext.SuppressFlow();
            retirement = RetireOnRequest();
        }
        finally
        {
            if (suppress) flow.Undo();
        }
    }

    internal static async ValueTask<RuntimeDriverFrontend> Create(
        ProcessRuntime runtime,
        object gate,
        DriverFrontendConfiguration configuration,
        CancellationToken cancellation,
        ErlDriverHostResponseGate? responseAdmission = null
    )
    {
        cancellation.ThrowIfCancellationRequested();
        runtime.RequireMixedExecution(ManagedOnlyDiagnostics.ExternalDriver);
        var dispatcher = runtime.AcquireDriverDispatcher422();
        RuntimeOsEnvironmentDriverLease? environment = null;
        ErlDriverHostChild? child = null;
        RuntimeDriverFrontend? owner = null;
        var prepared = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            environment = runtime.RequireOsEnvironment().AcquireDriverLease422();
            child = await ErlDriverHostChild.StartAsync(
                configuration.Package,
                configuration.Launch,
                async (request, token) =>
                {
                    await prepared.Task.ConfigureAwait(false);

                    return await owner!.Handle(request, token).ConfigureAwait(false);
                },
                async (message, token) =>
                {
                    await prepared.Task.ConfigureAwait(false);
                    await owner!.Event(message, token).ConfigureAwait(false);
                },
                cancellation,
                responseAdmission
            ).ConfigureAwait(false);
            owner = new(
                runtime,
                gate,
                configuration,
                child,
                dispatcher,
                environment
            );
            owner.drivers.StartWorker();
            owner.monitors.StartWorker();
            owner.StartSupervision();
            prepared.TrySetResult();
            var reply = await child.Peer.RequestAsync(
                ErlDriverHostOperation.Initialize,
                0,
                0,
                0,
                0,
                null,
                ErlDriverPrimitiveWire.Encode(
                    new ErlDriverInitializeRequest(configuration.SystemInfo, configuration.StartupDirectory)),
                cancellation
            ).ConfigureAwait(false);
            if (reply.NativeResult != 0 || reply.Data is not null)
                throw new InvalidDataException(DriverParentWireNames.Invalid);
            lock (gate)
            {
                cancellation.ThrowIfCancellationRequested();
                if (owner.closing) throw new IOException(DriverParentWireNames.Closed);
                owner.ready = true;
            }

            return owner;
        }
        catch (Exception initial)
        {
            if (initial is ErlDriverHostStartupFailure ownership) child = ownership.Child;
            prepared.TrySetException(initial);
            _ = prepared.Task.Exception;
            var failures = new List<Exception> { initial };
            if (owner is not null)
            {
                try
                {
                    await owner.BeginClose().ConfigureAwait(false);
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
            }
            else
            {
                if (child is not null)
                {
                    try
                    {
                        await child.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (Exception failure)
                    {
                        failures.Add(failure);
                    }
                    // A typed failed Start transfers the actual still-owned
                    // child. A faulted disposal is never a physical fence.
                    await child.PhysicalExit.ConfigureAwait(false);
                    try
                    {
                        await child.PhysicalCleanup.ConfigureAwait(false);
                    }
                    catch (Exception failure)
                    {
                        failures.Add(failure);
                    }
                }
                try
                {
                    environment?.Dispose();
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
                try
                {
                    dispatcher.Dispose();
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
            }
            if (failures.Count != 1) throw new AggregateException(failures);
            throw;
        }
    }

    internal IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> CreateDdllBodies()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            if (!ready) throw new InvalidOperationException(DriverParentWireNames.Invalid);

            return DdllNativeInvocation.Create(runtime, drivers);
        }
    }

    internal Task BeginClose()
    {
        lock (gate)
        {
            closing = true;
            ready = false;
            SealAsyncAccounting1170();
            retirementRequested.TrySetResult();

            return retirement;
        }
    }
}
