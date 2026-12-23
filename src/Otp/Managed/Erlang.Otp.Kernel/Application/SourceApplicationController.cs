namespace Erlang;

// Local, in-memory application specifications for source hosts without an
// installed OTP controller. The normal application API still owns dispatch.
internal sealed partial class SourceApplicationController
{
    private sealed record Specification(
        string? Module,
        Term Arguments,
        string[] Dependencies,
        IReadOnlyDictionary<Term, Term> Environment
    )
    {
        internal ProcessHandle? Master;
        internal Task<Term>? Startup;
        internal bool Stopping;
        internal volatile Pid? Root;
        internal Dictionary<Term, Term> Keys = new();
        internal long Sequence;

        internal bool Running => !Stopping && Master is { Completion.IsCompleted: false } && Started;

        internal bool Started => Startup is { IsCompletedSuccessfully: true } startup && startup.Result.Equals(Ok);
    }

    private readonly Dictionary<string, Specification> loaded = new(StringComparer.Ordinal);
    private static readonly Atom Ok = Term.A(ApplicationProtocol.Ok);

    private static Term Error(string tag, Term detail) => Term.Tuple(Term.A(ApplicationProtocol.Error), Term.Tuple(Term.A(tag), detail));

    internal static void Register(ModuleRegistry registry)
    {
        if (!registry.HasExport(ApplicationModule.Name, ApplicationApi.Load, 1))
        {
            foreach (var export in ApplicationModule.Exports)
            {
                if (export.Name is ApplicationApi.Load or ApplicationApi.Start or ApplicationApi.EnsureStarted
                    or ApplicationApi.Stop or ApplicationApi.Unload && export.Arity == 1
                    && !registry.HasExport(ApplicationModule.Name, export.Name, export.Arity))
                    registry.Register(
                        ApplicationModule.Name,
                        export.Name,
                        export.Arity,
                        (context, args) => ApplicationModule.Invoke(context, export.Name, args)
                    );
            }
        }
        if (registry.HasExport(ApplicationProtocol.Controller, ApplicationProtocol.LoadApplication, 1))
            return;
        var controller = Instances.GetValue(registry, _ => new());
        foreach (int arity in new[] { 2, 3 })
        {
            if (!registry.HasExport(ApplicationProtocol.Controller, ApplicationApi.GetEnv, arity))
                registry.Register(
                    ApplicationProtocol.Controller,
                    ApplicationApi.GetEnv,
                    arity,
                    (context, args) => ValueTask.FromResult(Otp.OtpApplicationEnvironment.For(context.Runtime)
                        .Get(args[0], args[1], args.Count == 3 ? args[2] : null))
                );
        }
        registry.Register(
            ApplicationProtocol.Controller,
            ApplicationProtocol.LoadApplication,
            1,
            (context, args) => ValueTask.FromResult(controller.Load(context.Runtime, args[0]))
        );
        registry.Register(
            ApplicationProtocol.Controller,
            ApplicationProtocol.UnloadApplication,
            1,
            (context, args) => ValueTask.FromResult(controller.Unload(context.Runtime, args[0]))
        );
        registry.Register(
            ApplicationProtocol.Controller,
            ApplicationProtocol.StartApplication,
            2,
            (context, args) => controller.Start(context, args[0], args[1])
        );
        registry.Register(
            ApplicationProtocol.Controller,
            ApplicationProtocol.StopApplication,
            1,
            (context, args) => controller.Stop(context, args[0])
        );
    }

    private static bool Parse(Term properties, out Specification spec)
    {
        var keys = new Dictionary<Term, Term>();
        string? module = null;
        Term arguments = Nil.Value;
        var environment = new Dictionary<Term, Term>();
        var dependencies = new List<string>();
        spec = null!;
        while (properties is Cons { Head: TupleTerm { Items: [Atom key, var value] } } pair)
        {
            keys[key] = value;
            properties = pair.Tail;
            switch (key.Name)
            {
                case ApplicationProtocol.Mod when value is not Nil:
                    if (value is not TupleTerm { Items: [Atom callback, var args] }) return false;
                    module = callback.Name;
                    arguments = args;
                    break;
                case ApplicationProtocol.Env:
                    Term entries = value;
                    while (entries is Cons { Head: TupleTerm { Items: [var setting, var configured] } } entry)
                    {
                        environment[setting] = configured;
                        entries = entry.Tail;
                    }
                    if (entries is not Nil) return false;
                    break;
                case ApplicationProtocol.Applications:
                    Term rest = value;
                    while (rest is Cons { Head: Atom dependency } cell)
                    {
                        dependencies.Add(dependency.Name);
                        rest = cell.Tail;
                    }
                    if (rest is not Nil) return false;
                    break;
            }
        }
        spec = new(
            module,
            arguments,
            dependencies.ToArray(),
            environment
        );

        spec.Keys = keys;
        keys.TryAdd(Term.A(ApplicationProtocol.Mod), Nil.Value);
        keys.TryAdd(Term.A(ApplicationProtocol.Applications), Nil.Value);
        keys.TryAdd(Term.A(ApplicationProtocol.OptionalApplications), Nil.Value);

        return properties is Nil;
    }

    private Term Load(ProcessRuntime runtime, Term input)
    {
        lock (loaded)
        {
            if (input is Atom existing)
            {
                if (loaded.ContainsKey(existing.Name))
                    return Error(ApplicationProtocol.AlreadyLoaded, input);
                if (!hosted)
                    return Error(ApplicationProtocol.NotLoaded, input);
                if (!catalog.TryGetValue(existing.Name, out var descriptor))
                    return Term.Tuple(
                        Term.A(ApplicationProtocol.Error),
                        Term.Tuple(Term.String(ApplicationProtocol.MissingFile), Term.String(existing.Name + ".app"))
                    );
                input = descriptor;
            }
            if (input is not TupleTerm { Items: [Atom { Name: ApplicationModule.Name }, Atom name, var properties] }
                || !Parse(properties, out var spec))
                return Error(ApplicationProtocol.BadApplication, input);
            if (!loaded.TryAdd(name.Name, spec)) return Error(ApplicationProtocol.AlreadyLoaded, input);
            Otp.OtpApplicationEnvironment.For(runtime).Install(name, spec.Environment);

            return Ok;
        }
    }

    private Term Unload(ProcessRuntime runtime, Term input)
    {
        lock (loaded)
        {
            if (input is not Atom name || !loaded.TryGetValue(name.Name, out var spec))
                return Error(ApplicationProtocol.NotLoaded, input);
            if (spec.Master is { Completion.IsCompleted: false }) return Error(ApplicationProtocol.Running, input);
            loaded.Remove(name.Name);
            Otp.OtpApplicationEnvironment.For(runtime).Unload(name);

            return Ok;
        }
    }

    private async ValueTask<Term> Start(ProcessContext caller, Term input, Term restart)
    {
        if (restart is not Atom { Name: ApplicationProtocol.Temporary }
            && (!hosted || restart is not Atom { Name: "transient" or "permanent" }))
            return Error(ApplicationProtocol.InvalidRestartType, restart);
        Task<Term> startup;
        lock (loaded)
        {
            if (input is not Atom name || !loaded.TryGetValue(name.Name, out var spec))
                return Error(ApplicationProtocol.NotLoaded, input);
            if (spec.Startup is { IsCompleted: false } pending)
            {
                // Like the controller's start_req list, join the in-flight attempt.
                startup = pending;
            }
            else
            {
                if (spec.Master is { Completion.IsCompleted: false }) return Error(ApplicationProtocol.AlreadyStarted, input);
                foreach (string dependency in spec.Dependencies)
                {
                    if (dependency is not (ApplicationProtocol.Kernel or ApplicationProtocol.Stdlib) &&
                        (!hosted || !Cons.Items(spec.Keys[Term.A(ApplicationProtocol.OptionalApplications)]).Contains(Term.A(dependency))) &&
                        (!loaded.TryGetValue(dependency, out var required) || !required.Running))
                        return Error(ApplicationProtocol.NotStarted, Term.A(dependency));
                }
                var ready = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
                spec.Stopping = false;
                spec.Root = null;
                if (hosted)
                    spec.Sequence = ++sequence;
                spec.Master = caller.Runtime.Spawn(context => Run(context, spec, ready), caller);
                startup = spec.Startup = AwaitStartup(ready.Task, spec.Master.Completion);
                if (hosted)
                    _ = Observe(
                        name,
                        spec,
                        spec.Master,
                        startup,
                        restart
                    );
            }
        }

        return await startup.WaitAsync(caller.Cancellation);
    }

    private static async Task<Term> AwaitStartup(Task<Term> ready, Task<Term> completion)
    {
        await Task.WhenAny(ready, completion);
        if (!ready.IsCompleted) return Term.Tuple(Term.A(ApplicationProtocol.Error), await completion);
        var result = await ready;
        if (!result.Equals(Ok)) await completion;

        return result;
    }

    private static Term Caught(ErlangException exception) => exception.ExceptionClass switch
    {
        ErlangExceptionClasses.Throw => exception.Reason,
        ErlangExceptionClasses.Exit => Term.Tuple(Term.A(ApplicationProtocol.ExitSignal), exception.Reason),
        _ => Term.Tuple(Term.A(ApplicationProtocol.ExitSignal), Term.Tuple(exception.Reason, exception.StackTraceTerm))
    };

    private static Term StartFailure(string module, Term arguments, Term result)
    {
        var call = Term.Tuple(Term.A(module), Term.A(ApplicationApi.Start), Term.List(Term.A(ApplicationProtocol.Normal), arguments));
        var reason = result switch
        {
            TupleTerm { Items: [Atom { Name: ApplicationProtocol.Error }, var detail] } => Term.Tuple(detail, call),
            TupleTerm { Items: [Atom { Name: ApplicationProtocol.ExitSignal }, Atom { Name: ApplicationProtocol.Normal }] } => Term.Tuple(result, call),
            _ => Term.Tuple(Term.A(ApplicationProtocol.BadReturn), Term.Tuple(call, result))
        };

        return Term.Tuple(Term.A(ApplicationProtocol.Error), reason);
    }

    private static async ValueTask<Term> Run(ProcessContext context, Specification spec, TaskCompletionSource<Term> ready)
    {
        context.TrapExits = true;
        var runtime = context.Runtime;
        var previous = runtime.GetGroupLeader(context);
        runtime.SetGroupLeader(context.Self, context.Self);
        try
        {
            // Remain available for I/O even while the linked child runs callbacks.
            var child = runtime.Spawn(process => RunApplication(process, spec, ready), context, link: true);
            while (true)
            {
                var message = await context.ReceiveAsync<Term>(term => term);
                if (IoDefaultDevice.IsRequest(message))
                    runtime.Send(previous, message);
                else if (message is Atom { Name: ApplicationApi.Stop })
                    runtime.Send(child.Pid, message);
                else if (message is TupleTerm { Items: [Atom { Name: ApplicationProtocol.ExitSignal }, Pid from, var reason] }
                    && from.Equals(child.Pid))
                {
                    if (reason is not Atom { Name: ApplicationProtocol.Normal })
                        throw new ErlangException(reason, ErlangExceptionClasses.Exit);

                    return Ok;
                }
            }
        }
        finally
        {
            await context.Runtime.TerminateApplicationGroupAsync(context);
        }
    }

    private static async ValueTask<Term> RunApplication(ProcessContext context, Specification spec, TaskCompletionSource<Term> ready)
    {
        context.TrapExits = true;
        var runtime = context.Runtime;
        Pid? root = null;
        Term state = Nil.Value;
        if (spec.Module is { } module)
        {
            Term result;
            try
            {
                result = await runtime.Modules.Call(
                    context,
                    module,
                    ApplicationApi.Start,
                    Term.A(ApplicationProtocol.Normal),
                    spec.Arguments
                );
            }
            catch (ErlangException exception)
            {
                result = Caught(exception);
            }
            if (result is not TupleTerm { Items: [Atom { Name: ApplicationProtocol.Ok }, Pid pid, ..] } tuple || tuple.Items.Count > 3)
            {
                ready.TrySetResult(StartFailure(module, spec.Arguments, result));

                return Ok;
            }
            root = spec.Root = pid;
            runtime.Link(context, pid);
            if (tuple.Items.Count == 3) state = tuple.Items[2];
            if (spec.Sequence != 0 && spec.Keys.TryGetValue(Term.A("start_phases"), out var phases) && phases is Cons)
            {
                var outcome = await StartPhases(context, module, phases);
                if (!outcome.Equals(Ok))
                {
                    ready.TrySetResult(outcome);

                    return Ok;
                }
            }
        }
        ready.SetResult(Ok);

        bool Exited(Term message) => message is TupleTerm { Items: [Atom { Name: ApplicationProtocol.ExitSignal }, Pid from, _] } && from.Equals(root);
        var reason = await context.ReceiveAsync<Term>(message => message is Atom { Name: ApplicationApi.Stop } || Exited(message) ? message : null);
        if (spec.Module is not null && runtime.Modules.HasExport(spec.Module, ApplicationProtocol.PrepStop, 1))
        {
            Term prepared;
            try
            {
                prepared = await runtime.Modules.Call(
                    context,
                    spec.Module,
                    ApplicationProtocol.PrepStop,
                    state
                );
            }
            catch (ErlangException exception)
            {
                prepared = Caught(exception);
            }
            // application_master tests the value of catch, including a returned EXIT tuple.
            if (prepared is not TupleTerm { Items: [Atom { Name: ApplicationProtocol.ExitSignal }, _] })
                state = prepared;
        }
        if (root is not null && reason is Atom)
        {
            runtime.Exit(context, root, Term.A(ApplicationProtocol.Shutdown));
            await context.ReceiveAsync<Term>(message => Exited(message) ? message : null);
        }
        if (spec.Module is not null)
        {
            try
            {
                await runtime.Modules.Call(
                    context,
                    spec.Module,
                    ApplicationApi.Stop,
                    state
                );
            }
            catch (ErlangException)
            {
                // OTP catches stop/1 failures after the root has shut down.
            }
        }

        if (reason is TupleTerm { Items: [_, _, var rootReason] } && rootReason is not Atom { Name: ApplicationProtocol.Normal })
            throw new ErlangException(rootReason, ErlangExceptionClasses.Exit);

        return Ok;
    }

    private async ValueTask<Term> Stop(ProcessContext context, Term input)
    {
        ProcessHandle master;
        bool requestStop;
        lock (loaded)
        {
            if (input is not Atom name || !loaded.TryGetValue(name.Name, out var spec)
                || !spec.Started || spec.Master is not { Completion.IsCompleted: false } running)
                return Error(ApplicationProtocol.NotStarted, input);
            requestStop = !spec.Stopping;
            spec.Stopping = true;
            master = running;
        }
        if (requestStop) context.Runtime.Send(master.Pid, Term.A(ApplicationApi.Stop));
        var reason = await master.Completion.WaitAsync(context.Cancellation);

        return reason is Atom { Name: ApplicationProtocol.Normal } ? Ok : Term.Tuple(Term.A(ApplicationProtocol.Error), reason);
    }
}
