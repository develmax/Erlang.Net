using System.Security.Cryptography;
using System.Text.Json;
using Erlang;
using static Erlang.Term;

if (args.Length != 3 || args[2] is not ("mixed" or "strict" or "stripped"))
    throw new ArgumentException("Expected the input directory, a fresh output directory and mixed, strict or stripped.");

var input = Path.GetFullPath(args[0]);
var output = Path.GetFullPath(args[1]);
Directory.CreateDirectory(output);
bool strict = args[2] != "mixed";
var library = typeof(ProcessRuntime).Assembly;
bool beam = File.Exists(Path.Combine(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll"));
int pinned = library.GetManifestResourceNames().Count(name => name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal));
if (args[2] == "stripped" && (beam || pinned != 0))
    throw new InvalidOperationException("Unexpected executor or pinned resources.");

Term[] Read(string name)
{
    var bytes = File.ReadAllBytes(Path.Combine(input, name + ".etf"));

    return Cons.Items(ExternalTermFormat.Decode(bytes)).ToArray();
}

var calls = Read("input").Cast<TupleTerm>().ToArray();
var oracle = Read("expected");
var self = Read("self");
var observer = Read("observer");
if (calls.Length != oracle.Length || self.Length == 0 || observer.Length != 0 && observer.Length != self.Length)
    throw new InvalidDataException("Incomplete input.");

var modules = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed("erlang")]);
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
    modules,
    new RuntimeLibraryStartupOptions { ManagedOnly = strict, DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 },
    CancellationToken.None
);
if (vm.ManagedOnly != strict)
    throw new InvalidOperationException("Execution policy mismatch.");

var limit = TimeSpan.FromSeconds(60);
var queries = new List<Term>();
var observed = new List<Term>();
var replies = new List<Term>();
var acknowledged = A("proceed");
var inspector = observer.Length == 0 ? null : vm.Spawn(async actor =>
{
    try
    {
        foreach (var check in observer)
        {
            var request = await actor.ReceiveAsync(value => value as TupleTerm, limit);
            if (request is null)
                throw new TimeoutException("Observer did not receive a snapshot request.");
            var pid = (Pid)request.Items[1];
            var result = await vm.Modules.Call(actor, "erlang", "process_info", pid, A("dictionary"));
            observed.Add(Tuple(request.Items[0], result));
            vm.Send(pid, acknowledged);
        }

        return A("ok");
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error);
        throw;
    }
});

var worker = vm.Spawn(async actor =>
{
    try
    {
        Term pid = await vm.Modules.Call(actor, "erlang", "self");
        for (int i = 0; i < calls.Length; i++)
        {
            string name = ((Atom)calls[i].Items[0]).Name;
            var parameters = Cons.Items(calls[i].Items[1]).ToArray();
            replies.Add(await vm.Modules.Call(actor, "erlang", name, parameters));
            if (name != "get" || parameters.Length != 0)
                continue;
            var info = await vm.Modules.Call(actor, "erlang", "process_info", pid, A("dictionary"));
            queries.Add(Tuple(I(i), info));
            if (inspector is null)
                continue;

            vm.Send(inspector.Pid, Tuple(I(i), pid));
            Term? reply = await actor.ReceiveAsync(value => value.Equals(acknowledged) ? value : null, limit);
            if (reply is null)
                throw new TimeoutException("Observer did not acknowledge the snapshot.");
        }
        if (actor.Dictionary.Count != 0)
            throw new InvalidOperationException("Leaked dictionary entries.");

        return A("ok");
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error);
        throw;
    }
});

var exit = await worker.Completion.WaitAsync(limit);
if (!exit.Equals(A("normal")))
    throw new InvalidOperationException(exit.ToString());
if (inspector is not null)
{
    var inspected = await inspector.Completion.WaitAsync(limit);
    if (!inspected.Equals(A("normal")))
        throw new InvalidOperationException(inspected.ToString());
}
if (strict)
    vm.AssertManagedOnly();

var differences = new List<object>();
var groups = new Dictionary<string, int>();
var summaries = new List<object>();
bool pass = true;
static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

void Compare(string name, Term[] expected, List<Term> actual)
{
    if (actual.Count != expected.Length)
        throw new InvalidDataException($"{name} has {actual.Count} rows, expected {expected.Length}.");
    int mismatches = 0;
    for (int i = 0; i < expected.Length; i++)
    {
        if (actual[i].Equals(expected[i]))
            continue;

        int index = name == "expected" ? i : (int)((Integer)((TupleTerm)expected[i]).Items[0]).Value;
        var call = calls[index];
        string key = name == "expected" ? $"{call.Items[0]}/{Cons.Items(call.Items[1]).Count()}" : name;
        groups[key] = groups.GetValueOrDefault(key) + 1;
        mismatches++;
        differences.Add(new
        {
            stream = name,
            index,
            key,
            call = call.ToString(),
            expected = expected[i].ToString(),
            actual = actual[i].ToString()
        });
    }

    var expectedBytes = File.ReadAllBytes(Path.Combine(input, name + ".etf"));
    var bytes = ExternalTermFormat.Encode(Cons.From(actual));
    bool identical = expectedBytes.AsSpan().SequenceEqual(bytes);
    File.WriteAllBytes(Path.Combine(output, name + ".actual.etf"), bytes);
    summaries.Add(new { name, count = expected.Length, mismatches, identical, expectedSha256 = Hash(expectedBytes), actualSha256 = Hash(bytes) });
    pass &= identical && mismatches == 0;
}

Compare("expected", oracle, replies);
Compare("self", self, queries);
Compare("observer", observer, observed);
var report = new
{
    runtimeSha256 = Hash(File.ReadAllBytes(library.Location)),
    strict,
    beam,
    pinned,
    mode = args[2],
    pass,
    summaries,
    groups
};
var options = new JsonSerializerOptions { WriteIndented = true };
File.WriteAllText(Path.Combine(output, "report.json"), JsonSerializer.Serialize(report, options));
File.WriteAllText(Path.Combine(output, "differences.json"), JsonSerializer.Serialize(differences, options));
Console.WriteLine(JsonSerializer.Serialize(report));

return pass ? 0 : 1;
