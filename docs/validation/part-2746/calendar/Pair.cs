using Erlang;
using System.Security.Cryptography;

const string module = "calendar";
const string observer = "calendar_contract_probe";
if (!string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),
        Path.GetFullPath(args[2]), StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Loaded an unexpected runtime assembly");
string[] dependencies = ["erlang", "lists", "proplists"];
var bytes = File.ReadAllBytes(Path.Combine(args[0], "Erlang.Otp.Stdlib.Beam/Otp/calendar.beam"));
var fixture = File.ReadAllBytes(Path.Combine(args[1], observer + ".beam"));
bool mismatch = false;
foreach (var managed in new[] { true, false })
{
    var selected = managed
        ? RuntimeModuleSelection.Managed(module, dependencies)
        : RuntimeModuleSelection.Beam(module, bytes, dependencies);
    var choices = new RuntimeLibrarySelection(dependencies.Select(RuntimeModuleSelection.Managed)
        .Append(selected).Append(RuntimeModuleSelection.Beam(observer, fixture, ["calendar", "erlang"])));
    await using var runtime = await ProcessRuntime.CreateAsync(choices);
    var receipt = runtime.LibrarySelection.Modules.Single(s => s.Module == module);
    var backend = receipt.Backend.ToString();
    if (managed != (receipt.Backend == RuntimeModuleBackend.Managed) || receipt.RegistryImports.Count != 0
        || receipt.Exports.Count(s => s.Name != "module_info") != 36
        || receipt.NativePrimitives.Count != 0
        || managed && (receipt.InputSha256 is not null || receipt.ManagedAssemblies.Count == 0)
        || !managed && receipt.InputSha256 != Convert.ToHexString(SHA256.HashData(bytes)))
        throw new InvalidOperationException("Selection mismatch");
    foreach (var file in new[] { "calendar_contract.etf", "calendar_local.etf" })
    {
        var data = File.ReadAllBytes(Path.Combine(args[1], file));
        var rows = Cons.Items(ExternalTermFormat.Decode(data)).Cast<TupleTerm>().ToArray();
        var actual = new List<Term>();
        int passed = 0;
        Exception? failure = null;
        var process = runtime.Spawn(async caller =>
        {
            try
            {
                foreach (var row in rows)
                {
                    Term fun = row.Items[0], arguments = row.Items[1], expected = row.Items[2];
                    var response = await runtime.Modules.Call(caller, observer, "worker", caller.Self, fun, arguments);
                    var delivered = await caller.ReceiveAsync(static message => message, TimeSpan.FromSeconds(10));
                    if (delivered is null || !delivered.Equals(response))
                        throw new InvalidOperationException($"Inconsistent worker message for {fun}");
                    if (!delivered.Equals(expected))
                    {
                        mismatch = true;
                        Console.WriteLine($"{backend} {file}/{actual.Count} {fun} {arguments}");
                        Console.WriteLine($" expected {expected}");
                        Console.WriteLine($" observed {delivered}");
                    }
                    else
                        passed++;
                    actual.Add(Term.Tuple(fun, arguments, ExternalTermFormat.Decode(ExternalTermFormat.Encode(delivered))));
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            return Term.A("ok");
        });
        var status = await process.Completion.WaitAsync(TimeSpan.FromMinutes(2));
        if (failure is not null || status is not Atom { Name: "normal" } || rows.Length != actual.Count)
            throw new InvalidOperationException($"Unexpected process exit {status} at row {actual.Count}", failure);
        var result = ExternalTermFormat.Encode(Cons.From(actual));
        File.WriteAllBytes(Path.Combine(args[1], backend + "-" + file), result);
        mismatch |= !result.SequenceEqual(data);
        Console.WriteLine($"{backend} {file} {passed}/{rows.Length} SHA-256 {Convert.ToHexString(SHA256.HashData(result))}");
    }
}
return mismatch ? 1 : 0;
