using System.Text.Json;
using Erlang;
using static MapFoldNames;

bool toList = args is [MapToListNames.Run or MapToListNames.Ambient, _, _];
bool ambient = toList && args[0] == MapToListNames.Ambient;
if (toList)
    args = args[1..];
string operation = toList ? MapToListNames.ToList : Fold;
int arity = toList ? MapToListNames.Arity : FoldArity;
if (args is not [_, Managed or Original or Isolated])
{
    Console.Error.WriteLine(toList ? MapToListNames.Usage : Usage);

    return 2;
}

void CheckEnvironment()
{
    if (args[1] != Isolated)
        return;
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(EnvironmentPath))
        || Directory.EnumerateFiles(AppContext.BaseDirectory, BeamPattern, SearchOption.AllDirectories).Any())
        throw new InvalidDataException(Owner);
    foreach (string assembly in Excluded)
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, assembly + DllExtension))
            || AppDomain.CurrentDomain.GetAssemblies().Any(item => item.GetName().Name == assembly))
            throw new InvalidDataException(Owner);
}

CheckEnvironment();
bool beam = args[1] == Original;
var modules = new List<RuntimeModuleSelection>
{
    beam ? RuntimeModuleSelection.Beam(Maps, File.ReadAllBytes(Image), Dependencies) : RuntimeModuleSelection.Managed(Maps),
    RuntimeModuleSelection.Managed(ErlangModule)
};
if (beam)
{
    modules.Add(RuntimeModuleSelection.Managed(Internal));
    modules.Add(RuntimeModuleSelection.Managed(Lists));
}
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
    new RuntimeLibrarySelection(modules),
    new RuntimeLibraryStartupOptions { ManagedOnly = !beam },
    CancellationToken.None
);

void CheckSelection()
{
    if (runtime.ManagedOnly == beam
        || (runtime.Modules.SourceOwner(Maps, operation, arity) is PreparedBeamImage) != beam
        || !runtime.Modules.HasExport(Maps, operation, arity))
        throw new InvalidDataException(Owner);
    var owner = runtime.LibrarySelection.Modules.Single(item => item.Module == Maps);
    if (beam
        ? owner.Backend != RuntimeModuleBackend.Beam || owner.InputSha256 != Digest
        : owner.Backend != RuntimeModuleBackend.Managed || owner.ManagedAssemblies.Count == 0)
        throw new InvalidDataException(Owner);
    if (!beam)
        runtime.AssertManagedOnly();
}

CheckSelection();
var cases = toList
    ? MapToListCapture.Read(runtime, File.ReadAllBytes(args[0]), ambient)
    : MapFoldCase.Read(runtime, File.ReadAllBytes(args[0]));
var observations = await MapFoldObservation.Run(runtime, cases, operation);
CheckSelection();
CheckEnvironment();
var report = new
{
    mode = args[1],
    runtime.ManagedOnly,
    owners = runtime.LibrarySelection.Modules.Select(item => new
    {
        item.Module,
        backend = item.Backend.ToString(),
        item.InputSha256,
        assemblies = item.ManagedAssemblies
    }),
    total = observations.Length,
    passed = observations.Count(item => item.Match),
    results = observations.Count(item => item.Result),
    exceptions = observations.Count(item => item.IsException),
    traces = observations.Count(item => item.Trace),
    groups = observations.GroupBy(item => item.Test.Category).Select(group => new
    {
        category = group.Key,
        total = group.Count(),
        passed = group.Count(item => item.Match),
        results = group.Count(item => item.Result),
        exceptions = group.Count(item => item.IsException),
        traces = group.Count(item => item.Trace)
    }),
    failures = observations.Where(item => !item.Match).Select(item => new
    {
        item.Test.Category,
        arguments = Cons.From(item.Test.Arguments).ToString(),
        expected = item.Test.Expected.ToString(),
        actual = item.Actual.ToString()
    })
};
Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

return report.passed == cases.Length ? 0 : 1;
