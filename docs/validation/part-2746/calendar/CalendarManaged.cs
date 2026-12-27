using Erlang;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

const string module = "calendar";
string[] dependencies = ["erlang", "lists", "proplists"];

static void Require(bool test, string explanation)
{
    if (!test)
        throw new InvalidOperationException(explanation);
}

static void CheckEnvironment()
{
    Require(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PATH")), "Expected an empty executable search path");
    Require(!typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(name =>
        name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)), "Pinned OTP resources found");
    Require(!File.Exists(Path.Combine(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll")), "BEAM engine found");
    Require(!Directory.EnumerateFiles(AppContext.BaseDirectory, "*.beam", SearchOption.AllDirectories).Any(),
        "Original BEAM files found");
    Require(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Erlang.Runtime.Beam"),
        "BEAM engine loaded");
}

CheckEnvironment();
var selection = new RuntimeLibrarySelection(dependencies.Select(RuntimeModuleSelection.Managed)
    .Append(RuntimeModuleSelection.Managed(module, dependencies)));
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
    selection, new RuntimeLibraryStartupOptions { ManagedOnly = true }, CancellationToken.None);
Require(vm.ManagedOnly && vm.LibrarySelection.Modules.Count == 4
    && vm.LibrarySelection.Modules.All(m => m.Backend == RuntimeModuleBackend.Managed
        && m.InputSha256 is null && m.RegistryImports.Count == 0 && m.ManagedAssemblies.Count != 0), "Unexpected selection");
var receipt = vm.LibrarySelection.Modules.Single(m => m.Module == module);
Require(receipt.NativePrimitives.Count == 0, "Unexpected native calendar implementation");
var expected = File.ReadAllBytes(args[0]);
var rows = Cons.Items(ExternalTermFormat.Decode(expected)).Cast<TupleTerm>().ToArray();
var actual = new List<Term>();
var signatures = new HashSet<(string,int)>();
var errors = 0;
Exception? failure = null;
var process = vm.Spawn(async context =>
{
    try
    {
        foreach (var row in rows)
        {
            var name = ((Atom)row.Items[0]).Name;
            var arguments = Cons.Items(row.Items[1]).ToArray();
            signatures.Add((name, arguments.Length));
            Term observation;
            try
            {
                var result = await vm.Modules.Call(context, module, name, arguments);
                observation = Term.Tuple(Term.A("ok"), result);
            }
            catch (ErlangException error)
            {
                errors++;
                observation = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
            }
            if (!row.Items[2].Equals(observation))
                Console.WriteLine($"MISMATCH {actual.Count} {name} {row.Items[1]} expected {row.Items[2]} actual {observation}");
            actual.Add(Term.Tuple(row.Items[0], row.Items[1], ExternalTermFormat.Decode(ExternalTermFormat.Encode(observation))));
        }
        foreach (var function in new[] { "local_time", "universal_time", "iso_week_number" })
        {
            async ValueTask<Term> Reference()
            {
                var clock = function == "universal_time" ? "universaltime" : "localtime";
                var value = (TupleTerm)await vm.Modules.Call(context, "erlang", clock);
                if (function != "iso_week_number")
                    return value;
                var fields = ((TupleTerm)value.Items[0]).Items;
                var day = new DateTime((int)((Integer)fields[0]).Value, (int)((Integer)fields[1]).Value,
                    (int)((Integer)fields[2]).Value);

                return Term.Tuple(Term.I(ISOWeek.GetYear(day)), Term.I(ISOWeek.GetWeekOfYear(day)));
            }
            Term before = await Reference();
            Term now = await vm.Modules.Call(context, module, function);
            Term after = await Reference();
            Require(before.CompareTo(now) <= 0 && now.CompareTo(after) <= 0, function);
            signatures.Add((function, 0));
        }
    }
    catch (Exception error)
    {
        failure = error;
    }
    return Nil.Value;
});
var status = await process.Completion.WaitAsync(TimeSpan.FromMinutes(3));
if (failure is not null)
    ExceptionDispatchInfo.Capture(failure).Throw();
Require(status is Atom { Name: "normal" } && rows.Length == actual.Count, "Process exit or missing rows");
Require(signatures.Count == 36 && signatures.SetEquals(receipt.Exports.Where(e => e.Name != "module_info")
    .Select(e => (e.Name,e.Arity))), "Calendar export coverage");
vm.AssertManagedOnly();
CheckEnvironment();
var resultBytes = ExternalTermFormat.Encode(Cons.From(actual));
File.WriteAllBytes(args[1], resultBytes);
Require(resultBytes.SequenceEqual(expected), "Different direct results or stacks");
Console.WriteLine($"Managed only, {signatures.Count} exports, {rows.Length} direct rows, {errors} errors, 3 clock checks");
Console.WriteLine(Convert.ToHexString(SHA256.HashData(resultBytes)));
