using Erlang;
using System.Text.Json;
using static CoreCheckNames;

if (args is [var suitePath, Suite])
    return await CoreCheckSuite.Execute(suitePath);

if (args.Length is not (2 or 4)
    || args[1] is not (nameof(RuntimeModuleBackend.Managed) or nameof(RuntimeModuleBackend.Beam))
    || (args.Length == 4) != (args[1] == nameof(RuntimeModuleBackend.Beam)))
{
    Console.Error.WriteLine(Usage);

    return 2;
}

var capture = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(args[0]));
string module = ((Atom)capture.Items[0]).Name;
if (module is not (Trees or Clauses))
    throw new InvalidDataException(UnsupportedCorpus);
bool managed = args[1] == nameof(RuntimeModuleBackend.Managed);
byte[] Bytes(string name) => File.ReadAllBytes(Path.Combine(name is Trees or Cerl or Clauses ? args[3] : args[2], name + BeamExtension));

RuntimeModuleSelection[] choices = managed ? ManagedSelection(module) :
[
    RuntimeModuleSelection.Beam(module, Bytes(module), module == Trees ? [Cerl, Lists, Ordsets] : [Cerl, Lists]),
    RuntimeModuleSelection.Beam(Cerl, Bytes(Cerl), [Lists, Maps, IoLib, Internal]),
    .. module == Trees ? new[] { RuntimeModuleSelection.Beam(Ordsets, Bytes(Ordsets), [Lists]) } : Array.Empty<RuntimeModuleSelection>(),
    RuntimeModuleSelection.BeamWithRegistryImports(IoLib, Bytes(IoLib), [Lists, Maps]),
    RuntimeModuleSelection.Beam(Lists, Bytes(Lists)),
    RuntimeModuleSelection.Beam(Maps, Bytes(Maps), [Lists, Internal]),
    RuntimeModuleSelection.Managed(Internal),
    RuntimeModuleSelection.Managed(ErlangModule)
];
var selection = new RuntimeLibrarySelection(choices);
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection,
    new RuntimeLibraryStartupOptions { ManagedOnly = managed }, CancellationToken.None);
var selected = runtime.LibrarySelection.Modules.Single(m => m.Module == module);
var expected = Cons.Items(capture.Items[1]).Cast<TupleTerm>()
    .Select(t => (((Atom)t.Items[0]).Name, (int)((Integer)t.Items[1]).Value)).ToHashSet();
string beamSha256 = Term.Text(capture.Items[4]);
var cases = Cons.Items(capture.Items[3]).Cast<TupleTerm>().ToArray();
var observed = cases.Select(row => (((Atom)row.Items[0]).Name, Cons.Items(row.Items[1]).Count())).ToHashSet();
if (expected.Count == 0 || !expected.SetEquals(observed)
    || !expected.SetEquals(selected.Exports.Where(e => e.Name != Metadata).Select(e => (e.Name, e.Arity)))
    || managed != (selected.Backend == RuntimeModuleBackend.Managed)
    || managed && selected.ManagedAssemblies.Count == 0
    || !managed && selected.InputSha256 != beamSha256)
    throw new InvalidDataException(UnsupportedCorpus);

if (!managed)
{
    foreach (TupleTerm entry in Cons.Items(capture.Items[2]))
    {
        string dependency = ((Atom)entry.Items[0]).Name;
        string operation = ((Atom)entry.Items[1]).Name;
        int degree = (int)((Integer)entry.Items[2]).Value;
        if (!runtime.Modules.HasExport(dependency, operation, degree))
            throw new InvalidDataException(UnsupportedImport + entry);
    }
}

foreach (var (name, arity) in expected)
{
    if (!runtime.Modules.HasExport(module, name, arity)
        || (runtime.Modules.SourceOwner(module, name, arity) is PreparedBeamImage) == managed)
        throw new InvalidDataException(UnsupportedCorpus);
}

static string Describe(Term term)
{
    string text = term.ToString()!;

    return text.Length > DiagnosticLength ? text[..DiagnosticLength] : text;
}

var failures = new List<object>();
int passed = 0;
int results = 0;
int traces = 0;
int callbacks = 0;
int effects = 0;
int exceptions = 0;
long before = GC.GetTotalAllocatedBytes();
int batchSize = managed ? ManagedCasesPerWorker : OriginalCasesPerWorker;
TimeSpan deadline = Deadline;
foreach (int[] batch in Enumerable.Range(0, cases.Length).Chunk(batchSize))
{
    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    ProcessHandle worker = runtime.Spawn(async context =>
    {
        try
        {
            if (batch[0] == 0)
            {
                await runtime.Modules.Call(
                    context,
                    ErlangModule,
                    SystemFlag,
                    Term.A(TraceDepthFlag),
                    Term.I(TraceDepth)
                );
                if (runtime.BacktraceDepth != TraceDepth)
                    throw new InvalidDataException(UnsupportedCorpus);
            }

            foreach (int i in batch)
            {
                var row = cases[i].Items;
                string name = ((Atom)row[0]).Name;
                var input = new CoreCheckInputs(context);
                Term[] arguments = Cons.Items(row[1]).Select(input.Argument).ToArray();
                TupleTerm actual;
                try
                {
                    Term result = await runtime.Modules.Call(
                        context,
                        module,
                        name,
                        arguments
                    );
                    actual = Term.Tuple(Term.A(Value), result);
                }
                catch (ErlangException error)
                {
                    actual = Term.Tuple(
                        Term.A(ExceptionTag),
                        Term.A(error.ExceptionClass),
                        CoreCheckInputs.View(error.Reason),
                        CoreCheckInputs.View(error.StackTraceTerm)
                    );
                }
                var oracle = (TupleTerm)row[2];
                bool exception = oracle.Items[0].Equals(Term.A(ExceptionTag));
                bool resultOk = exception
                    ? actual.Items.Take(3).SequenceEqual(oracle.Items.Take(3))
                    : actual.Equals(oracle);
                bool traceOk = !exception || actual.Items.Count == 4 && actual.Items[3].Equals(oracle.Items[3]);
                results += resultOk ? 1 : 0;
                exceptions += exception ? 1 : 0;
                traces += exception && traceOk ? 1 : 0;
                bool effectsOk = Cons.From(input.Events).Equals(row[3]);
                callbacks += row[3] is Cons ? 1 : 0;
                effects += effectsOk ? 1 : 0;
                if (resultOk && traceOk && effectsOk)
                    passed++;
                else if (failures.Count < DiagnosticLimit)
                    failures.Add(new
                    {
                        index = i,
                        name,
                        input = Describe(row[1]),
                        expected = Describe(oracle),
                        actual = Describe(actual),
                        traceOk,
                        effectsOk
                    });
            }
            done.TrySetResult();
        }
        catch (Exception error)
        {
            done.TrySetException(error);
        }

        return Nil.Value;
    });
    try
    {
        await done.Task.WaitAsync(deadline);
        await worker.Completion.WaitAsync(deadline);
    }
    catch (TimeoutException timeout)
    {
        throw new TimeoutException(TimedOut + batch[0], timeout);
    }
}
if (managed)
    runtime.AssertManagedOnly();
Console.WriteLine(JsonSerializer.Serialize(
    new
    {
        module,
        backend = selected.Backend.ToString(),
        exports = expected.Count,
        imports = Cons.Items(capture.Items[2]).Count(),
        beamSha256,
        total = cases.Length,
        passed,
        results,
        exceptions,
        callbacks,
        effects,
        traces,
        owners = runtime.LibrarySelection.Modules.Select(row => new { row.Module, backend = row.Backend.ToString(), row.InputSha256, row.ManagedAssemblies }),
        runtime.ManagedOnly,
        runtime.BacktraceDepth,
        selected.InputSha256,
        selected.ManagedAssemblies,
        allocatedProcessBytes = GC.GetTotalAllocatedBytes() - before,
        peakWorkingSetBytes = System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64,
        failures
    },
    new JsonSerializerOptions { WriteIndented = true }
));

return passed == cases.Length ? 0 : 1;
