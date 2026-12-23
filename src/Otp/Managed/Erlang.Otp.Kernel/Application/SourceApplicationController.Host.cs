using System.Runtime.CompilerServices;

namespace Erlang;

// Installed explicitly by application-aware hosts. Keep ordinary source hosts
// and runtimes with their own OTP controller on their existing paths.
internal sealed partial class SourceApplicationController
{
    private static readonly ConditionalWeakTable<ModuleRegistry, SourceApplicationController> Instances = new();
    private readonly Dictionary<string, Term> catalog = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource<Term> shutdown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool hosted;
    private long sequence;

    internal Task<Term> Completion(string name)
    {
        lock (loaded)
            return loaded[name].Master!.Completion;
    }

    internal Task<Term> Shutdown => shutdown.Task;

    internal static SourceApplicationController? Attach(ModuleRegistry registry)
    {
        if (!registry.HasExport(ApplicationProtocol.Controller, ApplicationProtocol.LoadApplication, 1))
            Register(registry);
        if (!Instances.TryGetValue(registry, out var controller))
            return null;
        if (controller.hosted)
            return controller;
        controller.hosted = true;
        foreach (var (function, arity) in ApplicationModule.Exports)
        {
            if (function is ApplicationApi.Start or ApplicationApi.EnsureStarted or ApplicationApi.EnsureAllStarted
                or ApplicationApi.GetKey or ApplicationApi.GetEnv or ApplicationApi.GetSupervisor or ApplicationApi.GetApplication
                or ApplicationApi.StartType or ApplicationApi.LoadedApplications or ApplicationApi.WhichApplications
                or ApplicationApi.Stop or ApplicationApi.Unload or ApplicationApi.Load
                && !registry.HasExport(ApplicationModule.Name, function, arity))
                registry.Register(
                    ApplicationModule.Name,
                    function,
                    arity,
                    (context, args) => ApplicationModule.Invoke(context, function, args)
                );
        }
        foreach (var (function, arity) in new (string, int)[]
        {
            (ApplicationProtocol.IsRunning, 1), (ApplicationApi.GetKey, 2), (ApplicationProtocol.GetPidKey, 2),
            (ApplicationProtocol.GetPidEnv, 2), (ApplicationApi.GetApplication, 1), (ApplicationProtocol.GetApplicationModule, 1),
            (ApplicationApi.StartType, 1), (ApplicationProtocol.GetMaster, 1), (ApplicationApi.LoadedApplications, 0),
            (ApplicationApi.WhichApplications, 0), (ApplicationApi.WhichApplications, 1)
        })
        {
            if (!registry.HasExport(ApplicationProtocol.Controller, function, arity))
                registry.Register(
                    ApplicationProtocol.Controller,
                    function,
                    arity,
                    (context, args) => ValueTask.FromResult(controller.Read(context, function, args))
                );
        }
        if (!registry.HasExport(ApplicationProtocol.Master, ApplicationProtocol.GetChild, 1))
            registry.Register(
                ApplicationProtocol.Master,
                ApplicationProtocol.GetChild,
                1,
                (context, args) => ValueTask.FromResult(controller.Read(context, ApplicationProtocol.GetChild, args))
            );

        return controller;
    }

    internal Term Install(ProcessRuntime runtime, Term descriptor)
    {
        if (descriptor is not TupleTerm { Items: [_, Atom name, _] })
            return Error(ApplicationProtocol.BadApplication, descriptor);
        lock (loaded)
        {
            var result = Load(runtime, descriptor);
            if (result.Equals(Ok))
                catalog.Add(name.Name, descriptor);

            return result;
        }
    }

    private Term Read(ProcessContext context, string function, IReadOnlyList<Term> args)
    {
        lock (loaded)
        {
            if (function is ApplicationApi.WhichApplications or ApplicationApi.LoadedApplications)
                return Cons.From(loaded.Where(pair => function == ApplicationApi.LoadedApplications || pair.Value.Running)
                    .Select(pair => Term.Tuple(Term.A(pair.Key), Value(pair.Value, "description"), Value(pair.Value, "vsn"))));

            Term input = args[0];
            var undefined = Term.A(ApplicationProtocol.Undefined);
            if (function == ApplicationProtocol.GetApplicationModule)
            {
                foreach (var (name, application) in loaded)
                    if (Cons.Items(Value(application, "modules")).Contains(input))
                        return Term.Tuple(Ok, Term.A(name));

                return undefined;
            }
            if (input is Pid)
            {
                foreach (var (name, application) in loaded)
                {
                    if (application.Master is not { Completion.IsCompleted: false } master || !master.Pid.Equals(input))
                        continue;

                    return function switch
                    {
                        ApplicationProtocol.GetChild when application.Root is { } root => Term.Tuple(root, Term.A(application.Module!)),
                        ApplicationProtocol.GetPidEnv => Otp.OtpApplicationEnvironment.For(context.Runtime).Get(Term.A(name), args[1]),
                        ApplicationProtocol.GetPidKey => Key(application, args[1]),
                        ApplicationApi.GetApplication => Term.Tuple(Ok, Term.A(name)),
                        ApplicationApi.StartType => Term.A(ApplicationProtocol.Normal),
                        _ => undefined
                    };
                }

                return undefined;
            }
            var spec = input is Atom app ? loaded.GetValueOrDefault(app.Name) : null;
            if (function == ApplicationProtocol.IsRunning)
            {
                bool running = spec?.Running == true || input is Atom { Name: ApplicationProtocol.Kernel or ApplicationProtocol.Stdlib };

                return Term.A(running ? ApplicationProtocol.True : ApplicationProtocol.False);
            }
            if (spec == null)
                return undefined;
            if (function == ApplicationProtocol.GetMaster)
                return spec.Running && spec.Root != null ? spec.Master!.Pid : undefined;

            return Key(spec, args[1]);
        }

        static Term Key(Specification spec, Term key) => spec.Keys.TryGetValue(key, out var value)
            ? Term.Tuple(Ok, value) : Term.A(ApplicationProtocol.Undefined);

        static Term Value(Specification spec, string name) => spec.Keys.GetValueOrDefault(Term.A(name), Nil.Value);
    }

    internal static SourceApplicationController? Hosted(ModuleRegistry registry)
        => Instances.TryGetValue(registry, out var controller) && controller.hosted ? controller : null;

    // The local controller has no gen_server mailbox. Keep independent requests
    // in flight, release dependants on completion and drain on the first error.
    internal async ValueTask<Term> StartGraph(
        ProcessContext caller,
        MapTerm graph,
        Term started,
        Term restart
    )
    {
        var pending = graph.Entries.ToDictionary(e => e.Key, e => Cons.Items(e.Value).ToHashSet());
        var running = new Dictionary<Term, Task<Term>>();
        Term? failure = null;
        while (running.Count != 0 || failure == null && pending.Count != 0)
        {
            if (failure == null)
            {
                foreach (var name in pending.Where(e => e.Value.Count == 0).Select(e => e.Key).ToArray())
                {
                    pending.Remove(name);
                    running.Add(name, Start(caller, name, restart).AsTask());
                }
            }
            if (running.Count == 0)
                throw new ErlangException(Term.A(ApplicationProtocol.Deadlock), ErlangExceptionClasses.Exit);
            var finished = await Task.WhenAny(running.Values);
            var app = running.First(e => e.Value == finished).Key;
            running.Remove(app);
            var result = await finished;
            if (result.Equals(Ok))
                started = new Cons(app, started);
            else if (!result.Equals(Error(ApplicationProtocol.AlreadyStarted, app)))
                failure ??= Term.Tuple(app, ((TupleTerm)result).Items[1]);
            foreach (var children in pending.Values)
                children.Remove(app);
        }
        if (failure == null)
            return Term.Tuple(Ok, Cons.From(Cons.Items(started).Reverse()));
        foreach (var name in Cons.Items(started))
            await Stop(caller, name);

        return Term.Tuple(Term.A(ApplicationProtocol.Error), failure);
    }

    private async Task Observe(
        Atom name,
        Specification spec,
        ProcessHandle master,
        Task<Term> startup,
        Term restart
    )
    {
        var started = await startup;
        if (started is TupleTerm { Items: [Atom { Name: ApplicationProtocol.Error }, var error] })
        {
            bool normal = error is TupleTerm { Items: [TupleTerm { Items: [Atom { Name: ApplicationProtocol.ExitSignal }, Atom { Name: ApplicationProtocol.Normal }] }, _] };
            if (restart is Atom { Name: "permanent" } || !normal && restart is Atom { Name: "transient" })
                shutdown.TrySetResult(Term.Tuple(Term.A("application_start_failure"), name, error));

            return;
        }
        var reason = await master.Completion;
        lock (loaded)
        {
            if (spec.Master != master || spec.Stopping)
                return;
            if (restart is Atom { Name: "permanent" }
                || restart is Atom { Name: "transient" } && reason is not Atom { Name: ApplicationProtocol.Normal })
                shutdown.TrySetResult(Term.Tuple(name, reason));
        }
    }

    internal async ValueTask StopAll(ProcessContext context)
    {
        string[] names;
        lock (loaded)
            names = loaded.Where(p => p.Value.Running).OrderByDescending(p => p.Value.Sequence).Select(p => p.Key).ToArray();
        foreach (var name in names)
            await Stop(context, Term.A(name));
    }

    private static async ValueTask<Term> StartPhases(ProcessContext context, string module, Term phases)
    {
        var type = Term.A(ApplicationProtocol.Normal);
        foreach (var row in Cons.Items(phases))
        {
            if (row is not TupleTerm { Items: [var phase, var args] })
                return Error(ApplicationProtocol.BadApplication, row);
            Term result;
            try
            {
                result = await context.Runtime.Modules.Call(
                    context,
                    module,
                    ApplicationProtocol.StartPhase,
                    phase,
                    type,
                    args
                );
            }
            catch (ErlangException exception)
            {
                result = Caught(exception);
            }
            if (result.Equals(Ok))
                continue;
            var call = Term.Tuple(Term.A(module), Term.A(ApplicationProtocol.StartPhase), Term.List(phase, type, args));
            if (result is TupleTerm { Items: [Atom { Name: ApplicationProtocol.Error }, var reason] })
                return Term.Tuple(Term.A(ApplicationProtocol.Error), Term.Tuple(reason, call));

            return Error("bad_return_value", Term.Tuple(call, result));
        }

        return Ok;
    }
}
