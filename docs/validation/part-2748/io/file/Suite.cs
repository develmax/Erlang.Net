using System.Security.Cryptography;
using Erlang;
using Erlang.Tests;

string route=args[0], release=args[1], stdlib=args[2], kernel=args[3], source=args[4];
if (route is not ("Managed" or "Beam") || !OperatingSystem.IsWindows()
    || !string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),release,StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Unexpected route, host or Release runtime");
if (Directory.EnumerateFileSystemEntries(".").Any())
    throw new InvalidOperationException("An empty working directory is required");
byte[] Read(string name) => File.ReadAllBytes(Path.Combine(name switch {
    "file_SUITE" => source,
    "file" or "raw_file_io" or "raw_file_io_list" or "application" => kernel,
    _ => stdlib
},name+".beam"));
var modules=LocalFileContract.Selection(route=="Beam" ? Read : null).ToList();
void Install(string name, params string[] dependencies)
{
    modules.RemoveAll(item => item.Module == name);
    modules.Add(RuntimeModuleSelection.BeamWithRegistryImports(name, Read(name), dependencies));
}
Install("io","erlang","unicode","net_kernel");
Install("timer","erlang","gen_server");
Install("file_SUITE","application","binary","erlang","file","filename","io","lists","os","prim_file",
    "proplists","string","timer","unicode");
var options=new RuntimeLibraryStartupOptions
{
    StartDirectoryServer=true, AllowDirectoryCreation=true, StartLocalFileServer=true, AllowLocalFileWrites=true
};
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules),options,default);
foreach (var entry in vm.LibrarySelection.Modules)
{
    if (entry.Backend == RuntimeModuleBackend.Beam)
    {
        string expected=Convert.ToHexString(SHA256.HashData(Read(entry.Module)));
        if (entry.InputSha256 != expected) throw new InvalidDataException(entry.Module);
        Console.WriteLine($"image {entry.Module} {expected} {string.Join(',',entry.RegistryImports)}");
    }
    if (entry.Module == "file" && entry.Backend.ToString() != route)
        throw new InvalidOperationException("Unexpected file owner");
}
string[] tests=["list_dir_error","file_info_bad","read_link_info_for_non_link","old_io_protocol","open_errors","exclusive","read_write_file","interleaved_read_write","list_dir","read_ahead"];
static Term Normalize(string path) => Term.String(char.ToLowerInvariant(path[0])+path[1..].Replace('\\','/'));
var results=new List<Term>();
var failed=new List<string>();
foreach (string name in tests)
{
    var priv=Directory.CreateDirectory(name).FullName;
    Exception? issue=null;
    var actor=vm.Spawn(async context =>
    {
        try
        {
            var config=Term.List(Term.Tuple(Term.A("priv_dir"),Normalize(priv)),
                                 Term.Tuple(Term.A("data_dir"),Normalize(source)));
            ValueTask<Term> Call(string op,params Term[] argv) => vm.Modules.Call(context,"file_SUITE",op,argv);
            LocalFileContract.Require((await Call("init_per_testcase",Term.A(name),config)).Equals(config));
            var result=await Call(name,config);
            LocalFileContract.Require(result is Atom { Name:"ok" });
            LocalFileContract.Require((await Call("end_per_testcase",Term.A(name),config)).Equals(config));
            results.Add(Term.Tuple(Term.A(name),Term.A("ok")));
        }
        catch(Exception e) { issue=e; }
        return Nil.Value;
    });
    var reason=await actor.Completion.WaitAsync(TimeSpan.FromMinutes(1));
    if (issue != null || reason is not Atom { Name:"normal" })
    {
        failed.Add(name);
        Console.WriteLine($"failed {name} {reason} {issue}");
    }
    else Console.WriteLine($"{name} ok");
}
if (failed.Count > 0) throw new InvalidDataException($"Suite failures: {string.Join(',',failed)}");
static Term Snapshot(string path)
{
    return Cons.From(Directory.EnumerateFileSystemEntries(path)
        .OrderBy(entry=>Path.GetFileName(entry),StringComparer.Ordinal)
        .Select(entry=>Term.Tuple(Term.String(Path.GetFileName(entry)),
            File.Exists(entry)?new BitString(File.ReadAllBytes(entry)):Snapshot(entry))));
}
var output=ExternalTermFormat.Encode(Term.Tuple(Cons.From(results),Snapshot(".")));
File.WriteAllBytes(args[5],output);
Console.WriteLine($"{route} suite {output.Length} {Convert.ToHexString(SHA256.HashData(output))}");
