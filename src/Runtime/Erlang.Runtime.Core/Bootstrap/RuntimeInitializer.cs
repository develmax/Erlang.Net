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

    internal void CaptureHomeArgument()
    {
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
