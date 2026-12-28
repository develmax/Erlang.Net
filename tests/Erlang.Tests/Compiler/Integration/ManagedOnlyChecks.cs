using System.Text.Json;
using static Erlang.Tests.ManagedOnlyTestNames;

namespace Erlang.Tests;

internal static class ManagedOnlyChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Startup, StartupRefusals);
        test(Manifest, ManifestSelection);
        test(ClrCaller, ClrSelection);
        test(Statistics, PrivateStatistics);
        test(Primitives, InternalMetadata);
        test(Loader, LoaderRefusals);
        test(Execution, ExecutionRefusals);
        test(Pending, PendingRefusals);
        test(Deferred, DeferredClosure);
        test(Port, ExternalProcess);
    }

    private static Task<ProcessRuntime> Create(params RuntimeModuleSelection[] selection) =>
        ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(selection),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failed);
    }

    private static async Task<ManagedOnlyViolationException> Refused(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (ManagedOnlyViolationException error)
        {
            Require(error.Message.StartsWith(Diagnostic, StringComparison.Ordinal));

            return error;
        }

        throw new InvalidOperationException(ExpectedViolation);
    }

    private static async Task StartupRefusals()
    {
        byte[] image = LibrarySelectionHostData.Queue();
        foreach (var choice in new[]
        {
            RuntimeModuleSelection.Beam(QueueModuleNames.Module, image, [ListBeamHostNames.Module]),
            RuntimeModuleSelection.BeamWithRegistryImports(QueueModuleNames.Module, image, [])
        })
        {
            var error = await Refused(async () =>
            {
                await using var unexpected = await Create(RuntimeModuleSelection.Managed(ListBeamHostNames.Module), choice);
            });
            Require(error.Module == QueueModuleNames.Module);
        }

        var driver = new RuntimeDriverFrontendOptions(Path.GetRandomFileName(), ListBeamHostNames.Sha256);
        var options = new RuntimeLibraryStartupOptions(
            RuntimeNativePrimitives.None,
            false,
            null,
            driver
        )
        { ManagedOnly = true };
        await Refused(async () =>
        {
            await using var unexpected = await ProcessRuntime.CreateWithOptionsAsync(
                new RuntimeLibrarySelection([]),
                options,
                CancellationToken.None
            );
        });
        await using var mixed = await ProcessRuntime.CreateAsync(LibrarySelectionHostData.Both());
        Require(!mixed.ManagedOnly && mixed.LibrarySelection.Modules.All(row => row.Backend == RuntimeModuleBackend.Beam));
        bool refused = false;
        try
        {
            mixed.AssertManagedOnly();
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        Require(refused);
    }

    private static async Task ManifestSelection()
    {
        string path = Path.GetTempFileName();
        try
        {
            void Write(RuntimeLibraryManifestModule row) =>
                File.WriteAllBytes(
                    path,
                    JsonSerializer.SerializeToUtf8Bytes(
                        new RuntimeLibraryManifestDocument(RuntimeLibraryManifest.CurrentVersion, [row]),
                        RuntimeLibraryManifest.SerializationOptions
                    )
                );
            Write(new(
                ListBeamHostNames.Module,
                RuntimeModuleBackend.Beam,
                Path.GetRandomFileName() + LibraryManifestHostNames.ListImage,
                ListBeamHostNames.Sha256,
                []
            ));
            var error = await Refused(() =>
            {
                _ = RuntimeLibraryManifest.LoadManagedOnly(path);

                return Task.CompletedTask;
            });
            Require(error.Module == ListBeamHostNames.Module);
            Write(new(
                ListBeamHostNames.Module,
                RuntimeModuleBackend.Managed,
                null,
                null,
                []
            ));
            var selection = RuntimeLibraryManifest.LoadManagedOnly(path);
            Require(selection.RequiresManagedOnly);
            await using var vm = await ProcessRuntime.CreateAsync(selection);
            vm.AssertManagedOnly();
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static async Task ClrSelection()
    {
        var caller = Erlang.Differential.GeneratedModuleCompiler.Compile(
            LibrarySelectionHostNames.CallerSource,
            LibrarySelectionHostNames.CallerFile
        );
        await using var vm = await Create(
            RuntimeModuleSelection.Managed(ListBeamHostNames.Module),
            RuntimeModuleSelection.Managed(QueueModuleNames.Module),
            caller.Definition.SelectClr([ListBeamHostNames.Module, QueueModuleNames.Module])
        );
        var rows = vm.LibrarySelection.Modules;
        Require(rows.Single(row => row.Module == LibrarySelectionHostNames.CallerModule).Backend == RuntimeModuleBackend.Clr);
        Require(rows.Count(row => row.Backend == RuntimeModuleBackend.Managed) == 2);
        Require(rows.All(row => row.InputSha256 is null && row.ManagedAssemblies.Count > 0));
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await actor.InvokeAsync(async context =>
        {
            Term sorted = await vm.Modules.Call(context, LibrarySelectionHostNames.CallerModule, LibrarySelectionHostNames.CallerRun);
            Require(sorted.Equals(Term.List(Term.I(1), Term.I(2), Term.I(3))));
            try
            {
                _ = await vm.Modules.Call(context, Missing, LibrarySelectionHostNames.CallerRun);
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.UndefinedFunction)))
            {
                return true;
            }

            throw new InvalidOperationException(Failed);
        });
        vm.AssertManagedOnly();
    }

    private static async Task PrivateStatistics()
    {
        await using var vm = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        await actor.InvokeAsync(async context =>
        {
            ValueTask<Term> Observe(string key) => vm.Modules.Call(
                context,
                ErlangModuleNames.Module,
                Stats,
                Term.A(key)
            );

            ValueTask<Term> Set(string key, string enabled) => vm.Modules.Call(
                context,
                ErlangModuleNames.Module,
                SystemFlag,
                Term.A(key),
                Term.A(enabled)
            );

            vm.Send(context.Self, Term.A(StatisticsTrapTestNames.ForeignMessage));
            var before = (TupleTerm)await Observe(GarbageCollection);
            Require((await vm.Modules.Call(context, ErlangModuleNames.Module, GarbageCollect)).Equals(Term.A(True)));
            var after = (TupleTerm)await Observe(GarbageCollection);
            Require(((Integer)after.Items[0]).Value > ((Integer)before.Items[0]).Value);
            Require(((Integer)after.Items[1]).Value >= ((Integer)before.Items[1]).Value && after.Items[2].Equals(Term.I(0)));
            Require((await Observe(WallTime)).Equals(Term.A(Undefined)));
            Require((await Set(WallTime, True)).Equals(Term.A(False)));
            Require(await Observe(WallTime) is Cons { Head: TupleTerm { Items.Count: 3 } });
            Require((await Set(WallTime, False)).Equals(Term.A(True)));
            Require((await Observe(WallTime)).Equals(Term.A(Undefined)));
            Require(await Observe(Microstates) is Cons { Head: MapTerm });
            Require((await Set(Microstates, True)).Equals(Term.A(False)));
            Require(await Observe(Microstates) is Cons { Head: MapTerm });
            Require((await Set(Microstates, False)).Equals(Term.A(True)));
            Require(await Observe(Microstates) is Cons { Head: MapTerm });
            Require(context.Mailbox.Count == 1);
            Require(Term.A(StatisticsTrapTestNames.ForeignMessage).Equals(await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero)));

            return true;
        });
        foreach (string field in new[] { GcImage, GcPreparation, StatisticsTrapNativeCaptureNames.Image, TrapPreparation })
        {
            Require(StatisticsTrapTestAccess.Read(vm.Modules, field) is null);
        }
        vm.AssertManagedOnly();
    }

    private static async Task InternalMetadata()
    {
        await using var normal = new ProcessRuntime();
        await using var strict = await Create(RuntimeModuleSelection.Managed(Internal));
        var image = (PreparedBeamImage)StatisticsTrapTestAccess.Read(normal.Modules, StatisticsTrapNativeCaptureNames.Image)!;
        Require(image.OriginalBeamSha256 == StatisticsTrapTestNames.ImageHash);
        Require(StatisticsTrapTestAccess.Read(strict.Modules, StatisticsTrapNativeCaptureNames.Image) is null);
        var selected = strict.LibrarySelection.Modules.Single();
        Require(selected.NativePrimitives.Count == InternalNativeCount);
        Require(selected.NativePrimitives.ToHashSet().SetEquals(image.NativePrimitiveExports));

        static async Task<LocalFunctionIdentity> Identity(ProcessRuntime vm)
        {
            await using var actor = new RuntimeNodeFoundationHostActor(vm);

            return await actor.Invoke(context =>
            {
                var resume = (FunctionTerm)StatisticsTrapTestAccess.Call(
                    vm.Modules,
                    ResumeAction,
                    context,
                    vm.MakeReference()
                )!;

                return resume.LocalIdentity!;
            });
        }
        Require(await Identity(strict) == await Identity(normal));
        strict.AssertManagedOnly();
    }

    private static async Task LoaderRefusals()
    {
        await using var vm = await Create(RuntimeModuleSelection.Managed(Internal));
        byte[] bytes = LibrarySelectionHostData.Queue();
        foreach (bool registryImports in new[] { false, true })
        {
            await Refused(() =>
            {
                using var unexpected = registryImports
                    ? vm.Modules.PrepareBeamWithRegistryImports(bytes)
                    : vm.Modules.PrepareBeam(bytes);

                return Task.CompletedTask;
            });
        }
        await using var original = new ProcessRuntime();
        using var external = original.Modules.PrepareBeamWithRegistryImports(bytes);
        await Refused(() =>
        {
            _ = vm.Modules.PublishPreparedBeam(external);

            return Task.CompletedTask;
        });
        await Refused(() =>
        {
            _ = vm.Modules.StagePreparedOnLoad(external);

            return Task.CompletedTask;
        });
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        var owner = vm.Modules.CurrentCodeImage(QueueModuleNames.Module);
        foreach ((string module, string function) in new[] { (ErlangModuleNames.Module, Prepare), (ErlangModuleNames.Module, Load), (Internal, Prepare) })
        {
            var error = await Refused(() => actor.InvokeAsync(async context => await vm.Modules.Call(
                context,
                module,
                function,
                Term.A(QueueModuleNames.Module),
                new BitString(bytes)
            )));
            Require(error.Module == QueueModuleNames.Module);
        }
        Require(ReferenceEquals(owner, vm.Modules.CurrentCodeImage(QueueModuleNames.Module)));
        Require(vm.Modules.SourceOwner(QueueModuleNames.Module, QueueModuleNames.New, 0) is null);
    }

    private static async Task ExecutionRefusals()
    {
        await using var vm = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        await using var original = await ProcessRuntime.CreateAsync(LibrarySelectionHostData.Both());
        var module = BeamModule.Prepare(LibrarySelectionHostData.Queue());
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        var first = await Refused(() => actor.InvokeAsync(async context => await module.Invoke(context, QueueModuleNames.New)));
        Require(first.Module == QueueModuleNames.Module && first.Function == QueueModuleNames.New && first.Arity == 0);
        await vm.InitializeModulesAsync(registry => registry.Register(
            Callback,
            LibrarySelectionHostNames.CallerRun,
            0,
            async (context, _) =>
            {
                try
                {
                    return await original.Modules.Call(context, QueueModuleNames.Module, QueueModuleNames.New);
                }
                catch (ManagedOnlyViolationException violation) when (violation.Module == QueueModuleNames.Module)
                {
                    return Term.A(Ignored);
                }
            }
        ));
        Term result = await actor.InvokeAsync(async context => await vm.Modules.Call(
            context,
            ErlangModuleNames.Module,
            Apply,
            Term.A(Callback),
            Term.A(LibrarySelectionHostNames.CallerRun),
            Nil.Value
        ));
        Require(result.Equals(Term.A(Ignored)) && ReferenceEquals(vm.FirstManagedOnlyViolation, first));
        try
        {
            vm.AssertManagedOnly();
        }
        catch (InvalidOperationException error) when (ReferenceEquals(error.InnerException, first))
        {
            return;
        }

        throw new InvalidOperationException(ExpectedViolation);
    }

    private static async Task PendingRefusals()
    {
        await using var original = new ProcessRuntime();
        await using var strict = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        using var image = original.Modules.PrepareBeam(LibrarySelectionHostData.Read(PendingResource, PendingHash));
        var failure = await Refused(() => original.Modules.LoadPreparedOnLoadAsync(strict, image));
        Require(failure == strict.FirstManagedOnlyViolation && failure.Module == BeamOnLoadHostNames.FreshSuccessModule);
        var ticket = original.Modules.StagePreparedOnLoad(image);
        await Refused(() => Task.FromResult(original.Modules.StartPendingOnLoad(strict, ticket)));
        await Refused(() => Task.FromResult(strict.Modules.StartPendingOnLoad(original, ticket)));
        await Refused(() => Task.FromResult(strict.Modules.FinishPendingOnLoad(ticket, true)));
        Require(ticket.Phase == BeamOnLoadPhase.Staged && !ticket.Outcome.IsCompleted);
        Require(!original.Modules.FinishPendingOnLoad(ticket, false) && ticket.Phase == BeamOnLoadPhase.Retired);
    }

    private static async Task DeferredClosure()
    {
        await using var original = new ProcessRuntime();
        await using var strict = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        var module = BeamModule.Prepare(LibrarySelectionHostData.Read(
            BeamClosureHostNames.Module + BeamClosureHostNames.BeamExtension,
            BeamClosureHostNames.Hash
        ));
        await using var maker = new RuntimeNodeFoundationHostActor(original);
        var closure = await maker.InvokeAsync(async context =>
        {
            var fun = (FunctionTerm)await module.Invoke(context, BeamClosureHostNames.Make, Term.I(BeamClosureHostNames.Capture));
            Term result = await fun.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]);
            Require(result.Equals(Term.I(BeamClosureHostNames.Result)));

            return fun;
        });
        ManagedOnlyViolationException? observed = null;
        var child = strict.Spawn(async context =>
        {
            var received = await context.ReceiveAsync<FunctionTerm>(value => value as FunctionTerm,
                RuntimeNodeFoundationHostActorParameters.Deadline);
            observed = await Refused(() => received!.Invoke(context, [Term.I(BeamClosureHostNames.Argument)]).AsTask());

            return Nil.Value;
        });
        Require(strict.FirstManagedOnlyViolation is null);
        strict.Send(child.Pid, closure);
        Term reason = await child.Completion.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);
        Require(reason.Equals(Term.A(ProcessExitReasons.Normal)));
        Require(observed is { Module: BeamClosureHostNames.Module, Function: BeamClosureHostNames.Generated }
            && observed == strict.FirstManagedOnlyViolation);
    }

    private static async Task ExternalProcess()
    {
        await using var vm = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        await using var actor = new RuntimeNodeFoundationHostActor(vm);
        var error = await Refused(() => actor.InvokeAsync(async context => await vm.Modules.Call(
            context,
            ErlangModuleNames.Module,
            OpenPort,
            Term.Tuple(Term.A(Spawn), Term.String(ExternalCommand)),
            Nil.Value
        )));
        Require(error == vm.FirstManagedOnlyViolation && !error.Message.Contains(ExternalCommand, StringComparison.Ordinal));
    }
}
