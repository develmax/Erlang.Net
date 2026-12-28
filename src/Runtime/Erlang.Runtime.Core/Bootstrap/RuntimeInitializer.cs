namespace Erlang;

internal sealed class RuntimeInitializer(ProcessContext context)
{
    private sealed record Work(Action<ModuleRegistry> Configure, TaskCompletionSource Completed);

    private static readonly Atom WorkSignal = Term.A(InitializationNames.WorkSignal);
    [ThreadStatic]
    private static RuntimeInitializer? current;

    private readonly object gate = new();
    private readonly Queue<Work> pending = new();
    private bool stopped;
    private string? homeArgument;
    private bool exposeArguments;
    private bool beamArgumentRequests;
    private bool exposeBootFiles;
    private (string Name, string Path)[] bootFiles = [];

    internal void CaptureBootFiles(RuntimeLibrarySelection selection, RuntimeLibrarySelectionSnapshot snapshot)
    {
        if (!exposeBootFiles) return;
        var files = new List<(string Name, string Path)>();
        foreach (var item in selection.Modules)
        {
            if (item.BootFile is not { } path) continue;
            var admitted = snapshot.Modules.Single(module => module.Module == item.Module);
            if (admitted.Backend != RuntimeModuleBackend.Beam ||
                admitted.InputSha256 != Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(item.OwnedImage.Span)))
                throw new InvalidOperationException(InitializationNames.BootFile);
            files.Add((item.Module, path));
        }
        Interlocked.Exchange(ref bootFiles, files.ToArray());
    }

    internal void EnableBeamArgumentRequests() => beamArgumentRequests = true;

    internal void CaptureHomeArgument(bool exposeArguments, bool exposeBootFiles)
    {
        this.exposeArguments = exposeArguments;
        this.exposeBootFiles = exposeBootFiles;
        // erlexec.c get_home runs before the Erlang program can change os:env.
        if (!OperatingSystem.IsWindows())
        {
            homeArgument = Environment.GetEnvironmentVariable(InitializationNames.HomeVariable);

            return;
        }
        string? drive = Environment.GetEnvironmentVariable(InitializationNames.HomeDrive);
        string? path = Environment.GetEnvironmentVariable(InitializationNames.HomePath);
        homeArgument = drive is not null && path is not null ? drive + path
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
    }

    public Task Completion { get; private set; } = Task.CompletedTask;

    public void Start()
    {
        context.TrapExits = true;
        context.Runtime.Register(InitializationNames.Module, context.Self);
        using (context.EnterFunction(InitializationNames.Module, InitializationNames.Boot, 1))
            context.Runtime.Modules.InstallPreloaded(registry =>
            {
                CoreModules.Register(registry);
                registry.PublishInitializer();
            });
        if (!context.Runtime.ManagedOnly)
            context.Runtime.Modules.PrewarmStatisticsTrapHelpers(context);
        Completion = context.Runtime.DispatchInitializer(context, Run);
    }

    public ValueTask Configure(Action<ModuleRegistry> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        context.Cancellation.ThrowIfCancellationRequested();
        if (ReferenceEquals(current, this))
        {
            context.Runtime.Modules.Apply(configure);

            return ValueTask.CompletedTask;
        }
        var work = new Work(configure, new(TaskCreationOptions.RunContinuationsAsynchronously));
        lock (gate)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (stopped)
                throw new OperationCanceledException(context.Cancellation);
            pending.Enqueue(work);
        }
        context.Mailbox.Send(WorkSignal);

        return new ValueTask(work.Completed.Task);
    }

    private async Task Run()
    {
        using var frame = context.EnterFunction(InitializationNames.Module, InitializationNames.Loop, 1);
        try
        {
            while (true)
            {
                var message = await context.ReceiveAsync(value => value);
                if (message is Atom { Name: InitializationNames.WorkSignal })
                {
                    while (Take() is { } work)
                    {
                        try
                        {
                            context.Runtime.ThrowIfHalted();
                            context.Cancellation.ThrowIfCancellationRequested();
                            var previous = current;
                            current = this;
                            try
                            {
                                context.Runtime.Modules.Apply(work.Configure);
                            }
                            finally
                            {
                                current = previous;
                            }
                            work.Completed.TrySetResult();
                        }
                        catch (OperationCanceledException) when (context.Cancellation.IsCancellationRequested)
                        {
                            work.Completed.TrySetCanceled(context.Cancellation);
                        }
                        catch (ProcessHaltTransfer transfer) when (ReferenceEquals(transfer.Runtime, context.Runtime))
                        {
                            work.Completed.TrySetCanceled();
                            throw;
                        }
                        catch (Exception exception)
                        {
                            work.Completed.TrySetException(exception);
                        }
                    }
                }
                else if (IoDefaultDevice.IsRequest(message))
                    await IoDefaultDevice.Execute(context, message);
                else if (message is TupleTerm { Items.Count: 2 } request && request.Items[0] is Pid from && request.Items[1] is Atom { Name: InitializationNames.GetStatus })
                {
                    context.Runtime.Send(
                        from,
                        Term.Tuple(
                        Term.A(InitializationNames.Module),
                        Term.Tuple(Term.A(InitializationNames.Started), Term.A(InitializationNames.Started))
                    )
                    );
                }
                else if (exposeBootFiles && message is TupleTerm
                { Items: [Pid loader, Atom { Name: InitializationNames.FetchLoaded }] })
                {
                    // OTP init:boot_loop/2 hands the accumulated file origins to
                    // code_server once. A later fetch cannot claim the same batch.
                    var loaded = Interlocked.Exchange(ref bootFiles, []);
                    var files = Cons.From(loaded.Select(row =>
                        (Term)Term.Tuple(Term.A(row.Name), Term.String(row.Path))));
                    context.Runtime.Send(loader, Term.Tuple(Term.A(InitializationNames.Module), files));
                }
                else if (exposeArguments && message is TupleTerm
                { Items: [Pid client, Atom { Name: InitializationNames.GetArguments }] })
                {
                    // Only flags actually captured by the embedded launch appear in this list.
                    Term arguments = homeArgument is { } value
                        ? Term.List(Term.Tuple(Term.A(InitializationNames.Home), Term.List(Term.String(value))))
                        : Nil.Value;
                    context.Runtime.Send(client, Term.Tuple(Term.A(InitializationNames.Module), arguments));
                }
                else if (beamArgumentRequests && message is TupleTerm
                {
                    Items: [Pid requester, Atom { Name: InitializationNames.GetArguments or InitializationNames.GetPlainArguments } command]
                } && context.Runtime.Modules.HasExport(InitializationNames.Module, command.Name, 0))
                {
                    // OTP init.erl do_handle_msg/2 answers both requests from
                    // #state.flags and #state.args. Neither is populated by an
                    // embedded BEAM launch. Host arguments belong to the host.
                    context.Runtime.Send(requester, Term.Tuple(Term.A(InitializationNames.Module), Nil.Value));
                }
                else if (message is TupleTerm { Items.Count: 2 } argumentRequest
                    && argumentRequest.Items[0] is Pid argumentCaller
                    && argumentRequest.Items[1] is TupleTerm { Items.Count: 2 } argument
                    && argument.Items[0] is Atom { Name: InitializationNames.GetArgument })
                {
                    // Only explicitly selected managed init captures the launcher's home argument.
                    Term result = argument.Items[1] is Atom { Name: InitializationNames.Home } && homeArgument is { } home
                        ? Term.Tuple(Term.A(InitializationNames.Success), Term.List(Term.List(Term.String(home))))
                        : Term.A(InitializationNames.NoArgument);
                    context.Runtime.Send(argumentCaller, Term.Tuple(
                        Term.A(InitializationNames.Module),
                        result
                    ));
                }
            }
        }
        catch (ProcessHaltTransfer transfer) when (ReferenceEquals(transfer.Runtime, context.Runtime))
        {
        }
        catch (OperationCanceledException) when (context.Terminated || context.Cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            lock (gate)
            {
                stopped = true;
                while (pending.TryDequeue(out var work))
                    work.Completed.TrySetCanceled(context.Cancellation);
            }
            context.Runtime.InitializationEnded(context);
        }
    }

    private Work? Take()
    {
        lock (gate)
            return pending.TryDequeue(out var work) ? work : null;
    }
}
