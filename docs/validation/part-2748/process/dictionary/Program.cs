using Erlang;
using static Erlang.Term;

if (args.Length != 2 || args[1] is not ("strict" or "mixed")) throw new ArgumentException();
string directory = Path.GetFullPath(args[0]);
bool strict = args[1] == "strict";
var modules = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang")]);
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(modules,
    new RuntimeLibraryStartupOptions { ManagedOnly = strict, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 },
    CancellationToken.None);
if (strict && (File.Exists(Path.Combine(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll"))
    || typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(name => name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal))))
    throw new InvalidOperationException("Unexpected original modules");
Term Read(string name) => ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(directory, name + ".etf")));
static IEnumerable<Term> Items(Term list)
{
    while (list is Cons node)
    {
        yield return node.Head;
        list = node.Tail;
    }
    if (list is not Nil) throw new ArgumentException();
}
var calls = Items(Read("input")).Cast<TupleTerm>().ToArray();
var oracle = Items(Read("expected")).ToArray();
if (calls.Length != oracle.Length || calls.Length != 1635) throw new InvalidDataException();
var results = new List<Term>();
var mismatches = new List<int>();
int infoChecks = 0;
var actor = runtime.Spawn(async c =>
{
    try
    {
        for (int i = 0; i < calls.Length; i++)
        {
            string name = ((Atom)calls[i].Items[0]).Name;
            if (name is not ("erase" or "put" or "get" or "get_keys" or "garbage_collect"))
                throw new ArgumentOutOfRangeException(nameof(name));
            var input = Items(calls[i].Items[1]).ToArray();
            var result = await runtime.Modules.Call(c, "erlang", name, input);
            results.Add(result);
            if (!result.Equals(oracle[i]))
            {
                if (mismatches.Count < 3)
                    Console.WriteLine($"{i} {calls[i]} wanted {oracle[i]} observed {result}");
                mismatches.Add(i);
            }
            if (name == "get" && input.Length == 0)
            {
                var self = await runtime.Modules.Call(c, "erlang", "self");
                var info = (TupleTerm)await runtime.Modules.Call(c, "erlang", "process_info", self, A("dictionary"));
                if (!info.Items[1].Equals(oracle[i]))
                    throw new InvalidOperationException($"process_info mismatch {i}");
                infoChecks++;
            }
        }
        return A("ok");
    }
    catch (Exception e)
    {
        Console.Error.WriteLine(e);
        throw;
    }
});
var exit = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(60));
if (!exit.Equals(A("normal"))) throw new InvalidOperationException(exit.ToString());
if (strict) runtime.AssertManagedOnly();
File.WriteAllBytes(Path.Combine(directory, "actual.etf"), ExternalTermFormat.Encode(Cons.From(results)));
Console.WriteLine($"calls {calls.Length} differences {mismatches.Count} process_info {infoChecks}");
foreach (var group in mismatches.GroupBy(i => $"{calls[i].Items[0]}/{Items(calls[i].Items[1]).Count()}"))
    Console.WriteLine($"{group.Key} {group.Count()} first {group.First()}");
return mismatches.Count == 0 ? 0 : 1;
