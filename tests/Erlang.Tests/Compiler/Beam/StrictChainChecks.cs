namespace Erlang.Tests;

// Root supplies bytes compiled from the five unchanged sibling Erlang files.
// No expected native result is manufactured and no source import is projected away.
internal static class StrictChainChecks
{
    internal static Task OrderAndMixedImports() => OrderAndMixedImports(StrictChainResources.Image);

    internal static Task Refusals() => Refusals(StrictChainResources.Image);

    internal static Task PreCanceled() => PreCanceled(StrictChainResources.Image);

    internal static Task CancelActualBlockedCallback() => CancelActualBlockedCallback(StrictChainResources.Image);

    internal static async Task OrderAndMixedImports(Func<string, byte[]> image)
    {
        string[] mutable = [StrictChainNames.B, StrictChainNames.A];
        var options = new RuntimeLibraryStartupOptions(onLoadOrder: mutable);
        mutable[0] = StrictChainNames.Failure;
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(Selection(image), options, default)
            .WaitAsync(StrictChainNames.Deadline);
        Require(options.OnLoadOrder[0] == StrictChainNames.B);
        Require(runtime.LibrarySelection.Modules.Count == 4);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term answer = await actor.InvokeAsync(async c => await runtime.Modules.Call(c, StrictChainNames.A, StrictChainNames.Run));
        Require(answer.Equals(Term.A(StrictChainNames.ReadyA)));
        Require(runtime.Modules.SourceOwner(StrictChainNames.A, StrictChainNames.Run, 0) is PreparedBeamImage);
        Require(runtime.Modules.SourceOwner(StrictChainNames.B, StrictChainNames.Run, 0) is PreparedBeamImage);
        // The complete import graph has Ordinary -> B -> Ordinary. It is legal.
    }

    internal static async Task Refusals(Func<string, byte[]> image)
    {
        await Refuse(() => ProcessRuntime.CreateAsync(Selection(image)));
        await Refuse(() => ProcessRuntime.CreateWithOptionsAsync(Selection(image),
            new RuntimeLibraryStartupOptions(onLoadOrder: [StrictChainNames.B]), default));
        await Refuse(() => ProcessRuntime.CreateWithOptionsAsync(
            Selection(image),
            new RuntimeLibraryStartupOptions(onLoadOrder: [StrictChainNames.B, StrictChainNames.A, StrictChainNames.Ordinary]),
            default
        ));
        await Refuse(() => ProcessRuntime.CreateWithOptionsAsync(Selection(image),
            new RuntimeLibraryStartupOptions(onLoadOrder: [StrictChainNames.A, StrictChainNames.B]), default));
        await Refuse(() => ProcessRuntime.CreateWithOptionsAsync(
            Selection(image, omitDependency: true),
            new RuntimeLibraryStartupOptions(onLoadOrder: [StrictChainNames.B, StrictChainNames.A]),
            default
        ));
        await Refuse(() => ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(StrictChainNames.Erlang),
            RuntimeModuleSelection.Beam(StrictChainNames.Failure, image(StrictChainNames.Failure), [StrictChainNames.Erlang])
        ]),
            new RuntimeLibraryStartupOptions(onLoadOrder: [StrictChainNames.Failure]),
            default
        ));
    }

    internal static async Task PreCanceled(Func<string, byte[]> image)
    {
        // Previously valid default-literal call sites must remain compile-unambiguous.
        await using (var legacyTwo = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection([]), default))
            Require(legacyTwo.LibrarySelection.Modules.Count == 0);
        await using (var legacyThree = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection([]), default, default))
            Require(legacyThree.LibrarySelection.Modules.Count == 0);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        bool canceled = false;
        try
        {
            await using var unexpected = await ProcessRuntime.CreateWithOptionsAsync(Selection(image),
                new RuntimeLibraryStartupOptions(onLoadOrder: [StrictChainNames.B, StrictChainNames.A]), stop.Token);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }
        Require(canceled);
    }

    internal static async Task CancelActualBlockedCallback(Func<string, byte[]> image)
    {
        using var stop = new CancellationTokenSource();
        var held = new TaskCompletionSource<Pid>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessRuntime? owned = null;
        var observer = LibrarySelectionPublicCancellationAccess.Observer();
        Action<string, ProcessRuntime, ProcessContext?>? previous = observer.Value;
        observer.Value = (phase, runtime, _) =>
        {
            if (phase != LibrarySelectionPublicCancellationNames.SetupPhase) return;
            owned = runtime;
            ProcessHandle listener = runtime.Spawn(async context =>
            {
                Term? notice = await context.ReceiveAsync(
                    term => term is TupleTerm tuple
                    && tuple.Items.Count == 2 && tuple.Items[0].Equals(Term.A(StrictChainNames.HeldNotice))
                    ? term : null,
                    StrictChainNames.Deadline
                );
                Require(notice is TupleTerm { Items.Count: 2 });
                held.TrySetResult((Pid)((TupleTerm)notice!).Items[1]);

                return Nil.Value;
            });
            runtime.Register(StrictChainNames.Observer, listener.Pid);
        };
        Task<ProcessRuntime> factory;
        try
        {
            factory = ProcessRuntime.CreateWithOptionsAsync(
                new RuntimeLibrarySelection([
                RuntimeModuleSelection.Managed(StrictChainNames.Erlang),
                RuntimeModuleSelection.Beam(StrictChainNames.Held, image(StrictChainNames.Held), [StrictChainNames.Erlang])
            ]),
                new RuntimeLibraryStartupOptions(onLoadOrder: [StrictChainNames.Held]),
                stop.Token
            );
        }
        finally
        {
            observer.Value = previous;
        }
        try
        {
            Pid callback = await held.Task.WaitAsync(StrictChainNames.Deadline);
            Require(owned is not null && owned.IsAlive(callback) && !factory.IsCompleted);
            stop.Cancel();
            bool canceled = false;
            try
            {
                await using var unexpected = await factory.WaitAsync(StrictChainNames.Deadline);
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            Require(canceled);
            Require(LibrarySelectionPublicCancellationAccess.Disposed(owned!));
            Require(LibrarySelectionPublicCancellationAccess.Dispatcher(owned!).IsCompletedSuccessfully);
            Require(!owned!.IsAlive(callback) && owned.LibrarySelection.Modules.Count == 0);
        }
        finally
        {
            stop.Cancel();
            try
            {
                if (owned is not null) await owned.DisposeAsync().AsTask().WaitAsync(StrictChainNames.Deadline);
            }
            finally
            {
                try
                {
                    _ = await factory.WaitAsync(StrictChainNames.Deadline);
                }
                catch (OperationCanceledException) { }
            }
        }
    }

    private static RuntimeLibrarySelection Selection(Func<string, byte[]> image, bool omitDependency = false) => new([
        RuntimeModuleSelection.Managed(StrictChainNames.Erlang),
        RuntimeModuleSelection.Beam(StrictChainNames.Ordinary, image(StrictChainNames.Ordinary),
            omitDependency ? [] : [StrictChainNames.B]),
        RuntimeModuleSelection.Beam(StrictChainNames.A, image(StrictChainNames.A), [StrictChainNames.Erlang, StrictChainNames.Ordinary]),
        RuntimeModuleSelection.Beam(StrictChainNames.B, image(StrictChainNames.B), [StrictChainNames.Erlang, StrictChainNames.Ordinary])
    ]);

    private static async Task Refuse(Func<Task<ProcessRuntime>> action)
    {
        bool refused = false;
        try
        {
            await using var unexpected = await action().WaitAsync(StrictChainNames.Deadline);
        }
        catch (Exception error) when (error is not TimeoutException && error is not OperationCanceledException)
        {
            refused = true;
        }
        Require(refused);
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(StrictChainNames.Error);
    }
}
