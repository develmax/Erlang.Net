using System.Reflection;
using System.Text.Json;
using Erlang;
using Erlang.Compiler;

ModuleDefinition[] modules = [];
Exception? loadError = null;
var loader = new Thread(() =>
{
    try
    {
        modules = Assembly.LoadFrom(Path.GetFullPath(args[0])).GetTypes()
            .Where(type => type.Namespace == "Erlang.Generated")
            .Select(type => type.GetProperty("Definition", BindingFlags.Static | BindingFlags.Public)?.GetValue(null))
            .OfType<ModuleDefinition>().ToArray();
    }
    catch (Exception error)
    {
        loadError = error;
    }
}, 32 * 1024 * 1024);
loader.Start();
loader.Join();
if (loadError is not null) throw loadError;

var astWalk = typeof(ModuleDefinition).Assembly.GetType("Erlang.Compiler.LocalFunctionEntries", throwOnError: true)!;
var entry = astWalk.GetMethod("ClauseExpressions", BindingFlags.Static | BindingFlags.NonPublic)!;
var walk = astWalk.GetMethod("Walk", BindingFlags.Static | BindingFlags.NonPublic)!;
var edges = new List<object>();
var dynamicCallers = new HashSet<string>(StringComparer.Ordinal);
int allCalls = 0;
foreach (ModuleDefinition module in modules)
{
    foreach (FunctionDefinition function in module.Functions)
    {
        string caller = $"{module.Name}:{function.Name}/{function.Arity}";
        var roots = (IEnumerable<Expr>)entry.Invoke(null, [function.Clauses])!;
        foreach (Expr root in roots)
        {
            var nodes = (IEnumerable<Expr>)walk.Invoke(null, [root])!;
            foreach (Expr node in nodes)
            {
                if (node is Expr.Apply)
                {
                    dynamicCallers.Add(caller);
                }

                if (node is not Expr.Call call)
                {
                    continue;
                }

                allCalls++;
                string? target = call.Module ?? module.CallBindings.Imports
                    .Where(import => import.Name == call.Function && import.Arity == call.Arguments.Count)
                    .Select(import => import.Module).FirstOrDefault();
                if ((target is null or "erlang") && call.Function == "apply")
                {
                    dynamicCallers.Add(caller);
                }

                if (target is "ets" or "digraph" or "digraph_utils" or "cerl_inline")
                {
                    edges.Add(new { Caller = caller, Target = $"{target}:{call.Function}/{call.Arguments.Count}" });
                }
            }
        }
    }
}
var report = new
{
    Definitions = modules.Length,
    AllSyntacticCallSites = allCalls,
    SelectedEdgeCount = edges.Count,
    Edges = edges,
    DynamicCallerCount = dynamicCallers.Count,
    DynamicCallers = dynamicCallers.Order(StringComparer.Ordinal).ToArray()
};
Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));