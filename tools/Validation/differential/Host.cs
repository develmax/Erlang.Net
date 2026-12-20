using Erlang;
using System.Reflection;

bool selected = args[0].StartsWith("selected-", StringComparison.Ordinal);
await using var runtime = selected
    ? await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("application")]))
    : new ProcessRuntime();
var registry = runtime.Modules;
var modules = args.Skip(1).ToArray();
if (args[0] == "beam")
    Erlang.Otp.OtpModules.Register(registry);
foreach (var module in modules)
{
    if (args[0] is "clr" or "selected-clr")
    {
        var type = Assembly.GetExecutingAssembly().GetType("Erlang.Generated.ErlangModule_" + module, true)!;
        var definition = (Erlang.Compiler.ModuleDefinition)type.GetProperty("Definition")!.GetValue(null)!;
        if (!await definition.LoadAsync(runtime))
        {
            Console.WriteLine("REJECT on_load");

            return 2;
        }
        continue;
    }
    using var image = registry.PrepareBeam(File.ReadAllBytes(module + ".beam"),
        new BeamDependencySelection(modules.SkipLast(1).Concat(["application", "erlang"])));
    if (image.HasOnLoad)
    {
        var result = await registry.LoadPreparedOnLoadAsync(runtime, image);
        Console.WriteLine("on_load " + result.Outcome.Returned);
        if (!result.Published)
        {
            Console.WriteLine("REJECT on_load");

            return 2;
        }
    }
    else if (registry.PublishPreparedBeam(image).Status != BeamPublicationStatus.Published)
        throw new InvalidOperationException(module);
}
var process = runtime.Spawn(async context =>
{
    var term = await registry.Call(context, modules.Last(), "value");
    Console.WriteLine("ETF " + Convert.ToBase64String(ExternalTermFormat.Encode(term)));

    return Term.A("ok");
});
var reason = await process.Completion.WaitAsync(TimeSpan.FromSeconds(10));
if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());
return 0;
