using Erlang;

await using var runtime = new ProcessRuntime();
Erlang.Generated.ErlangModule_main.Register(runtime.Modules);
var process = runtime.Spawn(async context =>
{
    var result = await runtime.Modules.Call(context, "main", "run");
    if (!result.Equals(Term.Tuple(Term.A("locked"), Term.I(2))))
        throw new InvalidOperationException(result.ToString());
    Console.WriteLine(result);

    return Nil.Value;
});

return (await process.Completion.WaitAsync(TimeSpan.FromSeconds(5))).Equals(Term.A("normal")) ? 0 : 1;
