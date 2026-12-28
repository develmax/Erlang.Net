namespace Erlang;

public sealed partial class ProcessRuntime
{
    public RuntimeLibrarySelectionSnapshot LibrarySelection { get; private set; } = RuntimeLibrarySelectionSnapshot.Empty;

    public static Task<ProcessRuntime> CreateAsync(
        RuntimeLibrarySelection libraries,
        CancellationToken cancellation = default
    ) => CreateAsync(libraries, RuntimeNativePrimitives.None, cancellation);

    public static Task<ProcessRuntime> CreateAsync(
        RuntimeLibrarySelection libraries,
        RuntimeNativePrimitives nativePrimitives,
        CancellationToken cancellation
    ) => CreateWithStartupOptionsAsync(
        libraries,
        new RuntimeLibraryStartupOptions(nativePrimitives),
        cancellation,
        false
    );

    public static Task<ProcessRuntime> CreateWithOptionsAsync(
        RuntimeLibrarySelection libraries,
        RuntimeLibraryStartupOptions options,
        CancellationToken cancellation
    ) => CreateWithStartupOptionsAsync(
        libraries,
        options,
        cancellation,
        true
    );

    private static async Task<ProcessRuntime> CreateWithStartupOptionsAsync(
        RuntimeLibrarySelection libraries,
        RuntimeLibraryStartupOptions options,
        CancellationToken cancellation,
        bool explicitOnLoad
    )
    {
        ArgumentNullException.ThrowIfNull(libraries);
        ArgumentNullException.ThrowIfNull(options);
        cancellation.ThrowIfCancellationRequested();
        bool managedOnly = options.ManagedOnly || libraries.RequiresManagedOnly;
        if (options.AllowDirectoryCreation && !options.StartDirectoryServer)
            throw new InvalidOperationException(PrimFileDirectory.MissingSupport);
        LocalFileSupport.Validate(libraries, options);
        if (managedOnly)
        {
            foreach (RuntimeModuleSelection choice in libraries.Modules)
            {
                if (choice.Backend == RuntimeModuleBackend.Beam)
                    throw new ManagedOnlyViolationException(ManagedOnlyDiagnostics.Startup, choice.Module);
            }
            if (options.DriverFrontend is not null)
                throw new ManagedOnlyViolationException(ManagedOnlyDiagnostics.ExternalDriver);
        }
        var observer = libraryStartupObserver.Value;
        var runtime = new ProcessRuntime(new ProcessRuntimeOptions
        {
            ManagedOnly = managedOnly,
            TimeWarpMode = options.TimeWarpMode,
            DirtyCpuSchedulerCount = options.DirtyCpuSchedulerCount,
            DirtyIoSchedulerCount = options.DirtyIoSchedulerCount
        });
        Task? setup = null;
        RuntimeLibraryPreparedSelection? plan = null;
        try
        {
            if (options.DriverFrontend is { } driverFrontend)
            {
                // The runtime is still exclusively factory-owned. Await actual
                // startup/rollback rather than abandoning it with WaitAsync.
                DriverFrontendConfiguration configuration = driverFrontend.Bind(runtime, cancellation);
                await RuntimeBootstrapDriverFrontend.Register(
                    runtime,
                    runtime.Modules,
                    configuration,
                    cancellation
                ).ConfigureAwait(false);
            }
            setup = runtime.InitializeModulesAsync(registry =>
            {
                var primitives = options.NativePrimitives;
                if (libraries.Modules.Any(choice => choice.Module == PersistentTermNativeNames.Module
                    && choice.Backend == RuntimeModuleBackend.Managed))
                    primitives |= RuntimeNativePrimitives.PersistentTermCore;
                RuntimeNativePrimitiveProviders.Register(runtime, registry, primitives);
                foreach (RuntimeModuleSelection selection in libraries.Modules)
                {
                    if (selection.Backend == RuntimeModuleBackend.Managed
                        && DirectOtpModuleNames.All.Contains(selection.Module, StringComparer.Ordinal))
                        RuntimeManagedLibraries.RegisterDirect(registry, selection.Module);
                }
                if (libraries.Modules.Any(choice => choice.Module == OsNativeNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    registry.InstallManagedOsPrimitives();
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Os);
                }
                if (libraries.Modules.Any(choice => choice.Module == PrimFileEncodingNames.ModuleName && choice.Backend == RuntimeModuleBackend.Managed))
                    registry.InstallManagedFileMetadata(options.AllowDirectoryCreation);
                LocalFileSupport.Register(libraries, registry, options);
                if (libraries.Modules.Any(choice => choice.Module == NetKernelNativeNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    registry.InstallManagedUnicodeIoFlag();
                if (libraries.Modules.Any(choice => choice.Module == CodeLibraryDependencies.Loader && choice.Backend == RuntimeModuleBackend.Managed))
                    LocalDirectoryLoader.Register(registry);
                if (libraries.Modules.Any(choice => choice.Module == ReNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    ManagedFilenameRegex.Register(registry);
                if (libraries.Modules.Any(choice => choice.Module == ZlibNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    ManagedZlib.Register(registry);
                if (libraries.Modules.Any(choice => choice.Module == InitializationNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    runtime.initializer.CaptureHomeArgument();
                    registry.InstallManagedInitArgument();
                }
                if (libraries.Modules.Any(choice => choice.Module == ErlAnnoNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.ErlAnno);
                if (libraries.Modules.Any(choice => choice.Module == PosixMessageNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.PosixMessage);
                if (libraries.Modules.Any(choice => choice.Module == OtpInternalNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.OtpInternal);
                if (libraries.Modules.Any(choice => choice.Module == ErlInternalNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.ErlInternal);
                if (libraries.Modules.Any(choice => choice.Module == CalendarLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Calendar);
                if (libraries.Modules.Any(choice => choice.Module == RandLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Rand);
                if (libraries.Modules.Any(choice => choice.Module == DigraphLibraryNames.Graph && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Digraph);
                if (libraries.Modules.Any(choice => choice.Module == DigraphLibraryNames.Utilities && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.DigraphUtils);
                if (libraries.Modules.Any(choice => choice.Module == SofsNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Sofs);
                if (libraries.Modules.Any(choice => choice.Module == CerlNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Cerl);
                if (libraries.Modules.Any(choice => choice.Module == CerlTreesNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.CerlTrees);
                if (libraries.Modules.Any(choice => choice.Module == CerlClausesNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.CerlClauses);
                if (libraries.Modules.Any(choice => choice.Module == Base64Names.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Base64);
                if (libraries.Modules.Any(choice => choice.Module == OrddictNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Orddict);
                if (libraries.Modules.Any(choice => choice.Module == ArrayNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Array);
                if (libraries.Modules.Any(choice => choice.Module == GbSetsNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.GbSets);
                if (libraries.Modules.Any(choice => choice.Module == GbTreesNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.GbTrees);
                if (libraries.Modules.Any(choice => choice.Module == DictNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Dict);
                if (libraries.Modules.Any(choice => choice.Module == SetsNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Sets);
                if (libraries.Modules.Any(choice => choice.Module == NetKernelNativeNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    NetKernelNodeMonitor.Register(registry);
                if (libraries.Modules.Any(choice => choice.Module == RpcLibraryModuleNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Rpc);
                }
                if (libraries.Modules.Any(choice => choice.Module == ErrorLoggerLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    registry.InstallManagedErrorLoggerPrimitive();
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.ErrorLogger);
                }
                if (libraries.Modules.Any(choice => choice.Module == LoggerLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Logger);
                }
                if (libraries.Modules.Any(choice => choice.Module == ApplicationLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Application);
                }
                if (libraries.Modules.Any(choice => choice.FileIoRequests))
                {
                    registry.InstallManagedIoPrimitive(false);
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.FileIoRequests);
                }
                else if (libraries.Modules.Any(choice => choice.Module == IoModuleNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    registry.InstallManagedIoPrimitive();
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Io);
                }
                // Install explicitly requested bootstrap entries before the
                // internal library fills missing primitives from its private image.
                if (options.BootstrapFileSystem)
                    RuntimeBootstrapFileSystem.Register(runtime, registry);
                RuntimeModuleSelection? internalChoice = libraries.Modules.SingleOrDefault(choice => choice.Module == ErtsInternalContract.Module);
                if (internalChoice is not null)
                {
                    registry.InstallErtsInternalLibrary(internalChoice.Backend == RuntimeModuleBackend.Managed);
                }
                if (libraries.Modules.Any(choice => choice.Module == DetsLibraryModuleNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Dets);
                }
                if (libraries.Modules.Any(choice => choice.Module == TimerLibraryModuleNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Timer);
                }
                if (libraries.Modules.Any(choice => choice.Module == FileNameEncodingNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    registry.InstallManagedFilePrimitive();
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.File);
                }
                if (libraries.Modules.Any(choice => choice.Module == FilenameLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Filename);
                if (libraries.Modules.Any(choice => choice.Module == FilelibLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Filelib);
                if (libraries.Modules.Any(choice => choice.Module == InterpreterCodeNativeNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Code);
                }
                if (libraries.Modules.Any(choice => choice.Module == LibrarySelectionNames.UnicodeUtilityModule && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.UnicodeUtil);
                if (libraries.Modules.Any(choice => choice.Module == RuntimeEtsFacetNames.Module))
                {
                    RuntimeBootstrapEtsLibrary.Register(runtime, registry);
                    if (libraries.Modules.Any(choice => choice.Module == RuntimeEtsFacetNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    {
                        RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Ets);
                    }
                }
                if (libraries.Modules.Any(choice => choice.Module == UnicodeNativeNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    registry.InstallManagedUnicodePrimitives();
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Unicode);
                }
                if (libraries.Modules.Any(choice => choice.Module == StringFloatNativeNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.String);
                if (libraries.Modules.Any(choice => choice.Module == GenEventLibraryModuleNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.GenEvent);
                }
                if (libraries.Modules.Any(choice => choice.Module == GenStatemLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.GenStatem);
                if (libraries.Modules.Any(choice => choice.Module == SysLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Sys);
                if (libraries.Modules.Any(choice => choice.Module == ProcLibLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.ProcLib);
                if (libraries.Modules.Any(choice => choice.Module == GenLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Gen);
                if (libraries.Modules.Any(choice => choice.Module == GenServerLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.GenServer);
                if (libraries.Modules.Any(choice => choice.Module == ErtsInternalProtocol.KernelRefc && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.KernelRefc);
                if (libraries.Modules.Any(choice => choice.Module == SequenceTraceNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.SeqTrace);
                if (libraries.Modules.Any(choice => choice.Module == SchedulerLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Scheduler);
                if (libraries.Modules.Any(choice => choice.Module == ErlTracerModule.Name && choice.Backend == RuntimeModuleBackend.Managed))
                    ErlTracerModule.Register(registry);
                if (libraries.Modules.Any(choice => choice.Module == SupervisorLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Supervisor);
                if (libraries.Modules.Any(choice => choice.Module == ErpcLibraryModuleNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                {
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.Erpc);
                }
                if (libraries.Modules.Any(choice => choice.Module == ErlCommentScan.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    ErlCommentScan.Register(registry);
                observer?.Invoke(LibraryStartupObservationNames.SetupBeforePrepare, runtime, null);
                cancellation.ThrowIfCancellationRequested();
            }).AsTask();
            await setup.WaitAsync(cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            plan = explicitOnLoad
                ? runtime.Modules.PrepareStartupLibrariesWithOnLoad(libraries, options.OnLoadOrder)
                : runtime.Modules.PrepareStartupLibraries(libraries);
            cancellation.ThrowIfCancellationRequested();
            setup = runtime.InitializeModulesAsync(registry =>
            {
                cancellation.ThrowIfCancellationRequested();
                registry.PublishStartupLibraries(plan);
                if (libraries.Modules.Any(choice => choice.Module == RandLibraryNames.Module && choice.Backend == RuntimeModuleBackend.Managed))
                    RuntimeManagedLibraries.RegisterStdlibFunctions(runtime, RuntimeManagedLibraryStage456.Rand);
            }).AsTask();
            await setup.WaitAsync(cancellation).ConfigureAwait(false);
            runtime.LibrarySelection = plan!.Images.Count == 0 && plan.ClrImages.Count == 0
                ? runtime.Modules.CaptureStartupLibraries(plan)
                : await runtime.FinishStartupLibraries(plan, cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            if (options.StartWorkingDirectoryServer || options.StartFileMetadataServer || options.StartDirectoryServer || options.StartLocalFileServer)
                RuntimeWorkingDirectoryServer.Start(runtime, options);

            return runtime;
        }
        catch (Exception error)
        {
            var cleanup = new List<Exception>();
            try
            {
                observer?.Invoke(LibraryStartupObservationNames.CleanupStarted, runtime, null);
            }
            catch (Exception observationFailure)
            {
                cleanup.Add(observationFailure);
            }
            try
            {
                Task disposal = runtime.DisposeAsync().AsTask();
                try
                {
                    if (runtime.disposed)
                        observer?.Invoke(LibraryStartupObservationNames.CleanupRetirementMarked, runtime, null);
                }
                catch (Exception observationFailure)
                {
                    cleanup.Add(observationFailure);
                }
                await disposal.ConfigureAwait(false);
            }
            catch (Exception failedCleanup)
            {
                cleanup.Add(failedCleanup);
            }
            if (runtime.disposed)
            {
                try
                {
                    await runtime.actorDispatcher.Completion.ConfigureAwait(false);
                }
                catch (Exception failedDrain)
                {
                    cleanup.Add(failedDrain);
                }
            }
            if (setup is not null)
            {
                try
                {
                    await setup.ConfigureAwait(false);
                }
                catch
                {
                    // Observe the private queued operation after owned shutdown.
                }
            }
            if (cleanup.Count != 0)
                throw new AggregateException(LibrarySelectionNames.Cleanup, new[] { error }.Concat(cleanup));

            throw;
        }
        finally
        {
            plan?.Dispose();
        }
    }

    private async Task<RuntimeLibrarySelectionSnapshot> FinishStartupLibraries(
        RuntimeLibraryPreparedSelection plan,
        CancellationToken cancellation
    )
    {
        var observer = libraryStartupObserver.Value;
        var result = new TaskCompletionSource<RuntimeLibrarySelectionSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle worker = Spawn(async context =>
        {
            entered.TrySetResult(context);
            try
            {
                foreach (string module in plan.OnLoadOrder)
                {
                    context.Cancellation.ThrowIfCancellationRequested();
                    BeamOnLoadResult loaded = await Modules.LoadPreparedOnLoadAsync(this, plan.Images[module]);
                    if (!loaded.Published)
                        throw new InvalidOperationException(
                            LibrarySelectionNames.OnLoadFailed
                            + LibrarySelectionNames.ContextSeparator + module
                            + LibrarySelectionNames.ContextSeparator + loaded.DownReason,
                            loaded.Outcome.Failure
                        );
                }
                Task admission = codePurger.WaitAsync(context.Cancellation);
                bool acquired = false;
                try
                {
                    await context.Mailbox.WaitForControlCompletion(admission, context.Cancellation);
                    await admission;
                    acquired = true;
                    observer?.Invoke(LibraryStartupObservationNames.PurgerPermitAcquired, this, context);
                    foreach (string module in plan.Images.Keys.Concat(plan.ClrImages.Keys).Order(StringComparer.Ordinal))
                        if (Modules.HasOldCode(module) && !await PurgeOldCode(context, module))
                            throw new InvalidOperationException(LibrarySelectionNames.Purge + LibrarySelectionNames.ContextSeparator + module);
                }
                finally
                {
                    if (!acquired)
                    {
                        try
                        {
                            await admission;
                            acquired = true;
                        }
                        catch (OperationCanceledException) when (context.Cancellation.IsCancellationRequested)
                        {
                        }
                    }
                    if (acquired)
                        codePurger.Release();
                }
                result.TrySetResult(Modules.CaptureStartupLibraries(plan));
            }
            catch (Exception error)
            {
                result.TrySetException(error);
                _ = result.Task.Exception;
            }

            return Nil.Value;
        });
        Task first = await Task.WhenAny(result.Task, worker.Completion).WaitAsync(cancellation).ConfigureAwait(false);
        if (ReferenceEquals(first, worker.Completion) && !result.Task.IsCompleted)
            throw new InvalidOperationException(LibrarySelectionNames.Worker);
        Term exit = await worker.Completion.WaitAsync(cancellation).ConfigureAwait(false);
        if (entered.Task.IsCompletedSuccessfully)
            await entered.Task.Result.Unwound.Task.WaitAsync(cancellation).ConfigureAwait(false);
        if (!exit.Equals(Term.A(ProcessExitReasons.Normal)))
            throw new InvalidOperationException(LibrarySelectionNames.Worker + LibrarySelectionNames.ContextSeparator + exit);

        return await result.Task.WaitAsync(cancellation).ConfigureAwait(false);
    }
}
