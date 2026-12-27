using System.Text;
using Erlang;
using Erlang.Tests;

string library = args[0], source = args[1], route = args[2];
string mode = args[3];
bool groups = mode == "groups";
Term groupState = Term.A("initial");
if (!OperatingSystem.IsWindows() || route is not ("Managed" or "Beam")
    || !string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),library,StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Unexpected host or runtime");

string work = Environment.CurrentDirectory;
string priv = Path.Combine(work,route);
if (Directory.Exists(priv))
    throw new InvalidOperationException("Expected a new suite directory");
Directory.CreateDirectory(priv);
string normalized = char.ToLowerInvariant(priv[0]) + priv[1..].Replace('\\','/');
string[] tests = ["wildcard_errors","otp_5960","ensure_path_single_dir","ensure_path_nested_dirs",
    "ensure_path_binary_args","ensure_path_invalid_path","ensure_dir_eexist",
    "ensure_path_relative_path","ensure_path_relative_path_dot_dot","safe_relative_path",
    "fold_files"];
if (mode == "whole")
    tests = [.. tests,"wildcard_one"];
if (groups)
    tests = ["generate","replay","setup","relative_loader","absolute_loader","relative_file","absolute_file"];
byte[] Read(string module) => File.ReadAllBytes(Path.Combine(source,module+".beam"));
var selections = FilelibContract.Selection(route == "Managed" ? null : Read("filelib")).ToList();
foreach (var module in new[] { "math","proplists" })
    selections.Add(RuntimeModuleSelection.Managed(module));
selections.Add(RuntimeModuleSelection.BeamWithRegistryImports("rand",Read("rand"),
    ["erlang","lists","maps","math"]));
selections.Add(RuntimeModuleSelection.BeamWithRegistryImports("filelib_SUITE",File.ReadAllBytes("filelib_SUITE.beam"),
    ["erlang","file","filelib","filename","lists","os","proplists","rand"]));
if (groups)
    selections.Add(RuntimeModuleSelection.BeamWithRegistryImports("filelib_groups",File.ReadAllBytes("filelib_groups.beam"),
        ["erlang","file","filelib","filename","filelib_SUITE","lists","proplists","rand"]));
var options = new RuntimeLibraryStartupOptions { StartDirectoryServer = true, AllowDirectoryCreation = true };
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(selections), options, default);
var entry = vm.LibrarySelection.Modules.Single(module => module.Module == "filelib");
FilelibContract.Require((entry.Backend == RuntimeModuleBackend.Managed) == (route == "Managed")
    && entry.RegistryImports.Count == 0 && entry.Exports.Count(export => export.Name != "module_info") == 24);

// Upstream setup and teardown requests are limited to this fresh suite directory.
// Production file_server_2 handles all directory creation, listings, links,
// metadata and cwd reads. Only fixture writes, removal and cwd changes are local.
const string server = "file_server_2";
var provider = (Pid)vm.WhereIs(server);
vm.Unregister(server);
var counts = new SortedDictionary<string,int>();
var times = new SortedDictionary<string,long>();
var cpu = new SortedDictionary<string,long>();
var bytes = new SortedDictionary<string,long>();
var digests = new SortedDictionary<string,string>();
using var process = System.Diagnostics.Process.GetCurrentProcess();
using var digest = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
long fixtureBytes = 0;
var adapter = vm.Spawn(async context =>
{
    while (true)
    {
        var message = await context.ReceiveAsync(value => value);
        if (message is not TupleTerm { Items: [Atom { Name:"$gen_call" }, TupleTerm { Items: [Pid caller, var tag] }, TupleTerm request] })
            throw new InvalidDataException("Unexpected suite request");
        var name = ((Atom)request.Items[0]).Name;
        counts[name] = counts.GetValueOrDefault(name) + 1;
        if (name is "get_cwd" or "read_file_info" or "read_link_info" or "list_dir" or "read_link")
        {
            vm.Send(provider,message);
            continue;
        }
        string raw = request.Items[1] is BitString binary ? Encoding.UTF8.GetString(binary.ToArray()) : Term.Text(request.Items[1]);
        string path = Path.GetFullPath(raw);
        bool within = path.StartsWith(priv + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
        if (!within && !(name == "set_cwd" && (Same(path,priv) || Same(path,work))))
            throw new InvalidDataException("Out-of-scope fixture path");
        for (string? check = path; check != null && !Same(check,work); check = Path.GetDirectoryName(check))
        {
            if ((File.Exists(check) || Directory.Exists(check)) && File.GetAttributes(check).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Unexpected fixture link");
        }
        switch (name)
        {
            case "make_dir":
                vm.Send(provider,message);
                continue;
            case "set_cwd":
                Directory.SetCurrentDirectory(path);
                break;
            case "write_file":
                var payload = ((BitString)request.Items[2]).ToArray();
                fixtureBytes += payload.Length;
                digest.AppendData(payload);
                using (var stream = File.Open(path,FileMode.CreateNew))
                    stream.Write(payload);
                break;
            case "delete":
                if (!File.Exists(path))
                    throw new InvalidDataException("Unexpected fixture deletion");
                File.Delete(path);
                break;
            case "del_dir":
                Directory.Delete(path);
                break;
            default:
                throw new InvalidDataException("Unexpected setup method " + name);
        }
        vm.Send(caller,Term.Tuple(tag,Term.A("ok")));
    }
});
vm.Register(server,adapter.Pid);
var config = Term.List(Term.Tuple(Term.A("priv_dir"),Term.String(normalized)));
var init = await Call("init_per_suite",config);
FilelibContract.Require(init.Equals(config));
var output = new List<Term>();
foreach(string name in tests)
{
    Console.WriteLine(route + " " + name);
    var token = Term.A(name);
    var setup = groups ? init : await Call("init_per_testcase",token,init);
    FilelibContract.Require(setup.Equals(init));
    try
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var prior = process.TotalProcessorTime;
        var previousBytes = fixtureBytes;
        var value = groups ? await Call("run",token,setup,groupState) : await Call(name,setup);
        if (groups)
        {
            var result = (TupleTerm)value;
            value = result.Items[0];
            groupState = result.Items[1];
        }
        times[name] = timer.ElapsedMilliseconds;
        cpu[name] = (long)(process.TotalProcessorTime-prior).TotalMilliseconds;
        bytes[name] = fixtureBytes-previousBytes;
        digests[name] = Convert.ToHexString(digest.GetHashAndReset());
        Console.WriteLine($"{route} {name} completed in {times[name]} ms");
        output.Add(Term.Tuple(token,value));
    }
    finally
    {
        Directory.SetCurrentDirectory(work);
    }
    if (!groups)
        FilelibContract.Require(await Call("end_per_testcase",token,setup) is Atom { Name:"ok" });
}
FilelibContract.Require(await Call("end_per_suite",init) is Atom { Name:"ok" });
var actual = ExternalTermFormat.Encode(Cons.From(output));
File.WriteAllBytes(route+"-suite.etf",actual);
Console.WriteLine($"{route} {mode} observations={output.Count} requests={System.Text.Json.JsonSerializer.Serialize(counts)}");
FilelibContract.Require(actual.SequenceEqual(File.ReadAllBytes("suite.etf")));
if (groups)
    FilelibContract.Require(bytes["setup"]==bytes["replay"] && digests["setup"]==digests["replay"]);
File.WriteAllText(route+"-suite.json",System.Text.Json.JsonSerializer.Serialize(new {cases=tests,elapsedMs=times,
    processCpuMs=cpu,writeBytes=bytes,writeSha256=digests,requests=counts,fixtureBytes}));

bool Same(string a,string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);

async Task<Term> Call(string name, params Term[] args)
{
    Term? result = null;
    var worker = vm.Spawn(async context =>
    {
        try
        {
            if (name is "wildcard_one" or "fold_files")
                _ = await vm.Modules.Call(context,"rand","seed",Term.A("default"),Term.Tuple(Term.I(1),Term.I(2),Term.I(3)));
            result = await vm.Modules.Call(context,groups && name=="run" ? "filelib_groups" : "filelib_SUITE",name,args);
        }
        catch (ErlangException error)
        {
            Console.WriteLine($"{name} {error.ExceptionClass} {error.Reason} {error.StackTraceTerm}");
            throw;
        }
        return Nil.Value;
    });
    var finished = await Task.WhenAny(worker.Completion,adapter.Completion).WaitAsync(TimeSpan.FromMinutes(5));
    if (finished == adapter.Completion)
        throw new InvalidOperationException($"Fixture process terminated: {await adapter.Completion}");
    var reason = await worker.Completion;
    if (result is null)
        throw new InvalidOperationException($"{name} terminated: {reason}");
    return result;
}
