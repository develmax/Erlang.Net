using Erlang;
using System.Text.Json;
using static DirectCheckNames;

if (args is [AnnotationCheckNames.RunSuite, var folder, Managed or Original, var repository])
    return await AnnotationSuiteReplay.RunCases(folder, args[2], repository);

if (args is [LanguageCheckNames.Run, _, Managed or Isolated] or [LanguageCheckNames.Run, _, Original, _])
{
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();
    int status = await LanguageReplay.Run(args);
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();

    return status;
}

if (args is [FreadCheckNames.Run, _, Managed or Isolated] or [FreadCheckNames.Run, _, Original, _])
{
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();
    int status = await FreadReplay.Run(args);
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();

    return status;
}

if (args is [MonitorCheckNames.Run, _, Managed or Isolated] or [MonitorCheckNames.Run, _, Original, _])
{
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();
    int status = await MonitorReplay.Run(args);
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();

    return status;
}

if (args is [KeyCheckNames.Run or KeyCheckNames.Prefix or KeyCheckNames.Tails or KeyCheckNames.FlatMap or KeyCheckNames.MapFoldLeft or KeyCheckNames.Sublist, _, Managed or Isolated] or [KeyCheckNames.Run or KeyCheckNames.Prefix or KeyCheckNames.Tails or KeyCheckNames.FlatMap or KeyCheckNames.MapFoldLeft or KeyCheckNames.Sublist, _, Original, _])
{
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();
    int status = await KeyReplay.Run(args);
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();

    return status;
}

if (args is [LinkedCheckNames.Admission, var mixed])
    return await LinkedAdmission.Check(mixed);

byte[]? incoming = CaptureTransport.Extract(ref args);
bool ambientAtoms = args is [CompilerCheckNames.Ambient or TypeCheckNames.Ambient, _, Managed or Isolated]
    or [CompilerCheckNames.Ambient or TypeCheckNames.Ambient, _, Original, _];
if (ambientAtoms)
    args[0] = args[0] == CompilerCheckNames.Ambient ? CompilerCheckNames.Run : TypeCheckNames.Run;

if (args is [LinkedCheckNames.Run or ControlCheckNames.Run or ServiceCheckNames.Run or ServerCheckNames.Run or ManagerCheckNames.Run or LibraryCheckNames.Run or CompilerCheckNames.Run or TypeCheckNames.Run or AssemblerCheckNames.Run or SharingCheckNames.Run or SsaCheckNames.Run or CallTypeCheckNames.Run or AnnotationCheckNames.Run or UtilityCheckNames.Run or XmlExportCheckNames.Run or DataCheckNames.Run, _, Managed or Isolated]
    or [LinkedCheckNames.Run or ControlCheckNames.Run or ServiceCheckNames.Run or ServerCheckNames.Run or ManagerCheckNames.Run or LibraryCheckNames.Run or CompilerCheckNames.Run or TypeCheckNames.Run or AssemblerCheckNames.Run or SharingCheckNames.Run or SsaCheckNames.Run or CallTypeCheckNames.Run or AnnotationCheckNames.Run or UtilityCheckNames.Run or XmlExportCheckNames.Run or DataCheckNames.Run, _, Original, _])
{
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();
    int status = await LinkedReplay.Run(args, ambientAtoms, incoming);
    if (args[2] == Isolated)
        IsolatedAssemblyCheck();

    return status;
}

if (args is [InspectAdmission, var file])
    return await DirectAdmission.Inspect(file);

bool traversal = args is [Traversal, ..];
if (traversal)
    args = args[1..];

if (args is not ([_, Managed or Isolated] or [_, Original or Connected, _]) && !(traversal && args is [_, OriginalLists, _]))
{
    Console.Error.WriteLine(Usage);
    Console.Error.WriteLine(KeyCheckNames.FlatMapUsage);
    Console.Error.WriteLine(KeyCheckNames.TraversalUsage);

    return 2;
}

static void IsolatedAssemblyCheck()
{
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(EnvironmentPath))
        || Directory.EnumerateFiles(AppContext.BaseDirectory, BeamPattern, SearchOption.AllDirectories).Any())
        throw new InvalidDataException(Dependency);
    foreach (string name in new[] { BeamEngine, Compiler, ClrModel })
    {
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, name + DllExtension))
            || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name))
            throw new InvalidDataException(Dependency);
    }
}

static string Text(Term term)
{
    string text = term.ToString()!;

    return text.Length > MaxTextLength ? text[..MaxTextLength] : text;
}

static void ValidateGraph(DirectCheckModule[] modules, DirectProbe[] calls, bool traversal)
{
    int expectedModules = traversal ? TraversalModules : ModuleCount;
    int expectedEntries = traversal ? TraversalEntries : EntryCount;
    var expected = modules.SelectMany(module => module.Exports.Select(e => (module.Name, e.Name, e.Arity))).ToHashSet();
    var observed = calls.Select(call => call.Key).ToHashSet();
    var values = calls.Where(call => !call.Exception).Select(call => call.Key).ToHashSet();
    if (modules.Length != expectedModules || modules.Select(module => module.Name).Distinct(StringComparer.Ordinal).Count() != expectedModules
        || expected.Count != expectedEntries || !expected.SetEquals(observed) || !expected.SetEquals(values))
        throw new InvalidDataException(Invalid);
}

static async Task CheckIndividualSelection(DirectCheckModule[] modules)
{
    foreach (var module in modules)
    {
        var selected = new RuntimeLibrarySelection(
        [
            RuntimeModuleSelection.Managed(module.Name, module.Dependencies),
            .. module.Dependencies.Select(name => RuntimeModuleSelection.Managed(name))
        ]);
        await using var one = await ProcessRuntime.CreateWithOptionsAsync(
            selected,
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
        module.Verify(one, false);
        foreach (var sibling in modules)
        {
            if (sibling.Name != module.Name && one.Modules.IsModuleLoaded(sibling.Name))
                throw new InvalidDataException(WrongOwner + sibling.Name);
        }
        var test = module.Cases.First(entry => !entry.Exception);
        var result = await DirectObservation.Observe(one, [test], false);
        if (result.Length != 1 || !result[0].Match)
            throw new InvalidDataException(Mismatch + module.Name);
        one.AssertManagedOnly();
    }
}

bool original = args[1] == Original;
bool connected = args[1] == Connected;
bool listImage = args[1] == OriginalLists;
bool strict = args[1] is Managed or Isolated;
if (args[1] == Isolated)
    IsolatedAssemblyCheck();

var capture = traversal ? TraversalCapture.Read(args[0]) : ExternalTermFormat.Decode(File.ReadAllBytes(args[0]));
var modules = Cons.Items(capture).Cast<TupleTerm>().Select(row => new DirectCheckModule(row)).ToArray();
DirectProbe[] calls = modules.SelectMany(module => module.Cases).ToArray();
ValidateGraph(modules, calls, traversal);
if (strict)
    await CheckIndividualSelection(modules);

var options = modules.Select(module =>
    original ? module.OriginalImage(args[2], module.Dependencies) : RuntimeModuleSelection.Managed(module.Name, module.Dependencies)).ToList();
foreach (string dependency in modules.SelectMany(module => module.Dependencies).Distinct(StringComparer.Ordinal))
    options.Add(listImage && dependency == Lists
        ? RuntimeModuleSelection.Beam(Lists, File.ReadAllBytes(Path.Combine(args[2], ListsImage)))
        : RuntimeModuleSelection.Managed(dependency));
if (!strict)
    options.Add(RuntimeModuleSelection.Managed(ErlangModule));
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
    new RuntimeLibrarySelection(options),
    new RuntimeLibraryStartupOptions { ManagedOnly = strict },
    CancellationToken.None
);
foreach (var module in modules)
    module.Verify(runtime, original, module.Dependencies);

if (listImage)
{
    var library = runtime.LibrarySelection.Modules.Single(module => module.Module == Lists);
    if (library.Backend != RuntimeModuleBackend.Beam || library.InputSha256 != ListsDigest
        || runtime.Modules.SourceOwner(Lists, ListMap, 2) is not PreparedBeamImage)
        throw new InvalidDataException(WrongOwner + Lists);
}

DirectConsumer[] consumers = [];
if (connected)
{
    var fixture = (TupleTerm)(traversal ? TraversalCapture.Read(args[2]) : ExternalTermFormat.Decode(File.ReadAllBytes(args[2])));
    string[] dependencies = Cons.Items(fixture.Items[1]).Cast<Atom>().Select(atom => atom.Name).ToArray();
    if (!dependencies.ToHashSet(StringComparer.Ordinal).SetEquals(modules.Select(module => module.Name)))
        throw new InvalidDataException(Invalid);
    var image = runtime.Modules.PrepareBeam(((BitString)fixture.Items[0]).ToArray(), new BeamDependencySelection(dependencies));
    if (image.Name != Consumer || runtime.Modules.PublishPreparedBeam(image).Status != BeamPublicationStatus.Published)
        throw new InvalidDataException(Invalid);
    calls = Cons.Items(fixture.Items[2]).Cast<TupleTerm>().Select(row => DirectProbe.From(row)).ToArray();
    ValidateGraph(modules, calls, traversal);
    if (traversal)
    {
        if (fixture.Items[3] is not Nil)
            throw new InvalidDataException(Invalid);
    }
    else
    {
        consumers = await DirectConsumer.Execute(runtime, fixture.Items[3]);
    }
}

long before = GC.GetTotalAllocatedBytes();
var batches = calls.Chunk(BatchSize).ToArray();
var observed = new List<DirectObservation>();
foreach (var pair in batches.Chunk(2))
{
    var results = await Task.WhenAll(pair.Select(batch => DirectObservation.Observe(runtime, batch, connected)));
    observed.AddRange(results.SelectMany(entries => entries));
}
long allocated = GC.GetTotalAllocatedBytes() - before;
foreach (var module in modules)
    module.Verify(runtime, original, module.Dependencies);
if (strict)
    runtime.AssertManagedOnly();
if (args[1] == Isolated)
    IsolatedAssemblyCheck();

var byEntry = observed.GroupBy(item => item.Probe.Key).Select(group => new
{
    module = group.Key.Item1,
    function = group.Key.Item2,
    arity = group.Key.Item3,
    total = group.Count(),
    passed = group.Count(item => item.Match),
    exceptions = group.Count(item => item.Probe.Exception),
    traces = group.Count(item => item.SameTrace)
});
var mismatches = observed.Where(item => !item.Match).Take(MaxDifferences).Select(item => new
{
    item.Probe.Module,
    item.Probe.Function,
    args = Text(Cons.From(item.Probe.Arguments)),
    expected = Text(item.Probe.Expected),
    actual = Text(item.Actual)
});
int passed = observed.Count(item => item.Match);
var report = new
{
    mode = args[1],
    runtime.ManagedOnly,
    moduleCount = modules.Length,
    individuallySelected = strict ? modules.Length : 0,
    consumers,
    entries = byEntry,
    total = observed.Count,
    passed,
    results = observed.Count(item => item.SameResult),
    exceptions = observed.Count(item => item.Probe.Exception),
    traces = observed.Count(item => item.SameTrace),
    owners = runtime.LibrarySelection.Modules.Select(m => new
    {
        m.Module,
        backend = m.Backend.ToString(),
        m.InputSha256,
        assemblies = m.ManagedAssemblies
    }),
    workerBatches = batches.Length,
    allocatedProcessBytes = allocated,
    peakWorkingSetBytes = System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64,
    failures = mismatches
};
Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

return passed == calls.Length && observed.Count == calls.Length ? 0 : 1;
