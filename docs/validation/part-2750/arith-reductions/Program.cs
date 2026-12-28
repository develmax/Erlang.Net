using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

if (args is not [var image, var profile, var destination])
    throw new ArgumentException("Expected a caller, profile and ETF output path.");

string name = Path.GetFileNameWithoutExtension(image);
if (name is not ("arithmetic_work" or "arithmetic_edges" or "arithmetic_carry"))
    throw new ArgumentException("Unexpected arithmetic caller.");

var code = File.ReadAllBytes(image);
var selection = new RuntimeLibrarySelection([
    RuntimeModuleSelection.Managed("erlang"),
    RuntimeModuleSelection.BeamWithRegistryImports(name, code, ["erlang"])
]);
var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
var providers = runtime.LibrarySelection.Modules;
var core = providers.Single(item => item.Module == "erlang");
var caller = providers.Single(item => item.Module == name);
string digest = Convert.ToHexString(SHA256.HashData(code));
if (providers.Count != 2 || core.Backend != RuntimeModuleBackend.Managed || core.InputSha256 is not null ||
    caller.Backend != RuntimeModuleBackend.Beam || !StringComparer.OrdinalIgnoreCase.Equals(caller.InputSha256, digest))
    throw new InvalidDataException("Unexpected erlang provider or caller.");
Console.Error.WriteLine($"caller {name} {digest} managed erlang");

var process = runtime.Spawn(async context =>
{
    try
    {
        var value = await runtime.Modules.Call(context, name, "run", A(profile));
        var data = ExternalTermFormat.Encode(value);
        File.WriteAllBytes(destination, data);
        Console.WriteLine($"{profile} {data.Length}");

        return A("ok");
    }
    catch (Exception error)
    {
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.Reason} {guest.StackTraceTerm}");
        Console.Error.WriteLine(error);
        throw;
    }
});

var exit = await process.Completion.WaitAsync(TimeSpan.FromSeconds(90));
if (!exit.Equals(A("normal")) || !File.Exists(destination))
    throw new InvalidOperationException($"Missing result {exit}");
