namespace Erlang;

// Local, in-memory application specifications for source hosts without an
// installed OTP controller. The normal application API still owns dispatch.
internal sealed class SourceApplicationController
{
    private sealed record Specification(string? Module, Term Arguments, string[] Dependencies)
    {
        internal ProcessHandle? Master;
    }

    private readonly Dictionary<string, Specification> loaded = new(StringComparer.Ordinal);
    private static readonly Atom Ok = Term.A("ok");
    private static Term Error(string tag, Term detail) => Term.Tuple(Term.A("error"), Term.Tuple(Term.A(tag), detail));

    internal static void Register(ModuleRegistry registry)
    {
        if (!registry.HasExport(ApplicationModule.Name, ApplicationApi.Load, 1))
        {
            foreach (var export in ApplicationModule.Exports)
            {
                if (export.Name is ApplicationApi.Load or ApplicationApi.Start or ApplicationApi.EnsureStarted
                    or ApplicationApi.Stop or ApplicationApi.Unload && export.Arity == 1)
                    registry.Register(ApplicationModule.Name, export.Name, export.Arity,
                        (context, args) => ApplicationModule.Invoke(context, export.Name, args));
            }
        }
        if (registry.HasExport(ApplicationProtocol.Controller, ApplicationProtocol.LoadApplication, 1))
            return;
        var controller = new SourceApplicationController();
        registry.Register(ApplicationProtocol.Controller, ApplicationProtocol.LoadApplication, 1,
            (_, args) => ValueTask.FromResult(controller.Load(args[0])));
        registry.Register(ApplicationProtocol.Controller, ApplicationProtocol.UnloadApplication, 1,
            (_, args) => ValueTask.FromResult(controller.Unload(args[0])));
        registry.Register(ApplicationProtocol.Controller, ApplicationProtocol.StartApplication, 2,
            (context, args) => controller.Start(context, args[0], args[1]));
        registry.Register(ApplicationProtocol.Controller, ApplicationProtocol.StopApplication, 1,
            (context, args) => controller.Stop(context, args[0]));
    }

    private static bool Parse(Term properties, out Specification spec)
    {
        string? module = null;
        Term arguments = Nil.Value;
        var dependencies = new List<string>();
        spec = null!;
        while (properties is Cons { Head: TupleTerm { Items: [Atom key, var value] } } pair)
        {
            properties = pair.Tail;
            switch (key.Name)
            {
                case "mod" when value is not Nil:
                    if (value is not TupleTerm { Items: [Atom callback, var args] }) return false;
                    module = callback.Name;
                    arguments = args;
                    break;
                case "applications":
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
        spec = new(module, arguments, dependencies.ToArray());
        return properties is Nil;
    }

    private Term Load(Term input)
    {
        lock (loaded)
        {
            if (input is Atom existing)
                return loaded.ContainsKey(existing.Name) ? Error("already_loaded", input)
                    : Error("not_loaded", input);
            if (input is not TupleTerm { Items: [Atom { Name: "application" }, Atom name, var properties] }
                || !Parse(properties, out var spec))
                return Error("bad_application", input);
            return loaded.TryAdd(name.Name, spec) ? Ok : Error("already_loaded", input);
        }
    }

    private Term Unload(Term input)
    {
        lock (loaded)
        {
            if (input is not Atom name || !loaded.TryGetValue(name.Name, out var spec))
                return Error("not_loaded", input);
            if (spec.Master is { Completion.IsCompleted: false }) return Error("running", input);
            loaded.Remove(name.Name);
            return Ok;
        }
    }

    private async ValueTask<Term> Start(ProcessContext caller, Term input, Term restart)
    {
        if (restart is not Atom { Name: "temporary" }) return Error("invalid_restart_type", restart);
        var ready = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle master;
        lock (loaded)
        {
            if (input is not Atom name || !loaded.TryGetValue(name.Name, out var spec))
                return Error("not_loaded", input);
            if (spec.Master is { Completion.IsCompleted: false }) return Error("already_started", input);
            foreach (string dependency in spec.Dependencies)
            {
                if (dependency is not ("kernel" or "stdlib") &&
                    (!loaded.TryGetValue(dependency, out var required) || required.Master is not { Completion.IsCompleted: false }))
                    return Error("not_started", Term.A(dependency));
            }
            master = spec.Master = caller.Runtime.Spawn(context => Run(context, spec, ready));
        }
        await Task.WhenAny(ready.Task, master.Completion).WaitAsync(caller.Cancellation);
        return ready.Task.IsCompleted ? await ready.Task : Term.Tuple(Term.A("error"), await master.Completion);
    }

    private static async ValueTask<Term> Run(ProcessContext context, Specification spec, TaskCompletionSource<Term> ready)
    {
        context.TrapExits = true;
        var runtime = context.Runtime;
        Pid? root = null;
        Term state = Nil.Value;
        if (spec.Module is { } module)
        {
            var result = await runtime.Modules.Call(context, module, "start", Term.A("normal"), spec.Arguments);
            if (result is not TupleTerm { Items: [Atom { Name: "ok" }, Pid pid, ..] } tuple || tuple.Items.Count > 3)
            {
                ready.TrySetResult(result is TupleTerm { Items: [Atom { Name: "error" }, _] }
                    ? result : Error("bad_return", result));
                return Ok;
            }
            root = pid;
            runtime.Link(context, pid);
            if (tuple.Items.Count == 3) state = tuple.Items[2];
        }
        ready.SetResult(Ok);
        bool Exited(Term message) => message is TupleTerm { Items: [Atom { Name: "EXIT" }, Pid from, _] } && from.Equals(root);
        var reason = await context.ReceiveAsync<Term>(message => message is Atom { Name: "stop" } || Exited(message) ? message : null);
        if (root is not null && reason is Atom)
        {
            if (runtime.Modules.HasExport(spec.Module!, "prep_stop", 1))
                state = await runtime.Modules.Call(context, spec.Module!, "prep_stop", state);
            runtime.Exit(context, root, Term.A("shutdown"));
            await context.ReceiveAsync<Term>(message => Exited(message) ? message : null);
        }
        if (spec.Module is not null)
            await runtime.Modules.Call(context, spec.Module, "stop", state);
        return Ok;
    }

    private async ValueTask<Term> Stop(ProcessContext context, Term input)
    {
        ProcessHandle master;
        lock (loaded)
        {
            if (input is not Atom name || !loaded.TryGetValue(name.Name, out var spec)
                || spec.Master is not { Completion.IsCompleted: false } running)
                return Error("not_started", input);
            master = running;
        }
        context.Runtime.Send(master.Pid, Term.A("stop"));
        var reason = await master.Completion.WaitAsync(context.Cancellation);
        return reason is Atom { Name: "normal" } ? Ok : Term.Tuple(Term.A("error"), reason);
    }
}
