using Erlang;
using Erlang.Compiler;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;

var module = args[0];
int count = int.Parse(args[1]);
var samples = new List<object>();
await using var runtime = new ProcessRuntime();
var registry = runtime.Modules;
long start = Stopwatch.GetTimestamp();
var type = Assembly.GetExecutingAssembly().GetType("Erlang.Generated.ErlangModule_" + module, true)!;
type.GetMethod("Register")!.Invoke(null, [registry]);
double load = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
var process = runtime.Spawn(async context =>
{
    start = Stopwatch.GetTimestamp();
    var expected = await registry.Call(context, module, "value");
    double cold = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
    var definition = (ModuleDefinition)type.GetProperty("Definition")!.GetValue(null)!;
    var body = definition.Functions.Single(f => f.Name == "value").Clauses.Single().Body;
    var literal = new Expr.Literal(expected);

    async Task Sample(string stage, Func<ValueTask<Term>> call)
    {
        for (int i = 0; i < 500; i++)
        {
            if (!expected.Equals(await call()))
            {
                throw new InvalidOperationException(stage);
            }
        }

        long before = GC.GetTotalAllocatedBytes(true);
        long tick = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
        {
            if (!expected.Equals(await call()))
            {
                throw new InvalidOperationException(stage);
            }
        }

        double ns = Stopwatch.GetElapsedTime(tick).TotalNanoseconds;
        long bytes = GC.GetTotalAllocatedBytes(true) - before;
        samples.Add(new { stage, ns, bytes });
    }

    await Sample("registry", () => registry.Call(context, module, "value"));
    await Sample("invoke", () => Execution.InvokeAsync(
        definition,
        "value",
        context,
        []
    ));
    await Sample("body", () => Execution.EvaluateAsync(body, context));
    await Sample("literal", () => Execution.EvaluateAsync(literal, context));
    string etf = Convert.ToBase64String(ExternalTermFormat.Encode(expected));
    Console.WriteLine(JsonSerializer.Serialize(new { load, cold, etf, samples }));

    return Term.A("ok");
});
var reason = await process.Completion.WaitAsync(TimeSpan.FromMinutes(2));
if (!reason.Equals(Term.A("normal")))
{
    throw new InvalidOperationException(reason.ToString());
}
