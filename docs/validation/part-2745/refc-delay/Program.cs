using Erlang;
using static Erlang.Term;

var selection = new RuntimeLibrarySelection([
    RuntimeModuleSelection.Managed("gen"),
    RuntimeModuleSelection.Managed("gen_server"),
    RuntimeModuleSelection.Managed("proc_lib"),
    RuntimeModuleSelection.Managed("sys"),
    RuntimeModuleSelection.Managed("timer"),
    RuntimeModuleSelection.Managed("erlang"),
    RuntimeModuleSelection.Managed("erts_internal"),
    RuntimeModuleSelection.Managed("lists"),
    RuntimeModuleSelection.Managed("maps"),
    RuntimeModuleSelection.Managed("kernel_refc", ["erts_internal", "gen_server", "maps"]),
    RuntimeModuleSelection.Beam("refc_delay", File.ReadAllBytes(args[0]), ["erlang", "sys", "timer"])
]);
await using var runtime = await ProcessRuntime.CreateAsync(selection);
Exception? fault = null;
var handle = runtime.Spawn(async context =>
{
    try
    {
        var server = (TupleTerm)await runtime.Modules.Call(context, "kernel_refc", "start_link");
        if (!server.Items[0].Equals(A("ok")))
            throw new InvalidOperationException(server.ToString());
        Term value = await runtime.Modules.Call(context, "refc_delay", "run");
        if (!value.Equals(Tuple(A("true"), A("false"), A("false"))))
            throw new InvalidOperationException(value.ToString());
        Term result = await runtime.Modules.Call(context, "gen_server", "stop", A("kernel_refc"));
        if (!result.Equals(A("ok")))
            throw new InvalidOperationException(result.ToString());
        Console.WriteLine(value);
    }
    catch (Exception error)
    {
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.ExceptionClass}:{guest.Reason} {guest.StackTraceTerm}");
        fault = error;
    }
    return Nil.Value;
});
var exit = await handle.Completion.WaitAsync(TimeSpan.FromSeconds(30));
if (fault is not null)
    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(fault).Throw();
if (!exit.Equals(A("normal")))
    throw new InvalidOperationException(exit.ToString());
