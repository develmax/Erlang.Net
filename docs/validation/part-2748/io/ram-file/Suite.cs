using System.Reflection;
using System.Security.Cryptography;
using Erlang;
using Erlang.Tests;

string route=args[0], release=args[1], stdlib=args[2], kernel=args[3], source=args[4];
if (args.Length!=7 || route is not ("Managed" or "Beam") || args[6] is not ("ordinary" or "sparse")
    || !OperatingSystem.IsWindows()
    || !string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),release,StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Unexpected route, host or Release runtime");
if (Directory.EnumerateFileSystemEntries(".").Any())
    throw new InvalidOperationException("An empty working directory is required");
bool sparse=args[6]=="sparse";
if(sparse)
{
    var asm=typeof(ProcessRuntime).Assembly;
    var pages=asm.GetType("Erlang.RamFilePages",true)!;
    var port=asm.GetType("Erlang.RamFilePortProcess",true)!;
    if(port.GetField("contents",BindingFlags.Instance|BindingFlags.NonPublic)?.FieldType!=pages)
        throw new InvalidOperationException("This check requires the paged RAM driver.");
}
byte[] Read(string name) => File.ReadAllBytes(Path.Combine(name switch {
    "ram_file_SUITE" => source,
    "file" or "raw_file_io" or "raw_file_io_list" or "ram_file" => kernel,
    _ => stdlib
},name+".beam"));
var modules=LocalFileContract.Selection(route=="Beam"?Read:null).ToList();
var file=modules.Single(item=>item.Module=="file");
var fileDependencies=file.Dependencies.Append("ram_file");
modules[modules.IndexOf(file)]=route=="Beam"
    ? RuntimeModuleSelection.BeamWithRegistryImports("file",Read("file"),fileDependencies)
    : RuntimeModuleSelection.Managed("file",fileDependencies);
modules.Add(route=="Beam"?RuntimeModuleSelection.Beam("ram_file",Read("ram_file"),RamFileContractNames.Dependencies)
                          :RuntimeModuleSelection.Managed("ram_file",RamFileContractNames.Dependencies));
modules.RemoveAll(item=>item.Module=="io");
modules.Add(RuntimeModuleSelection.BeamWithRegistryImports("io",Read("io"),["erlang","unicode","net_kernel"]));
modules.Add(RuntimeModuleSelection.Beam("ram_file_SUITE",Read("ram_file_SUITE"),
    ["erlang","file","filename","io","lists","proplists","ram_file"]));
var options=new RuntimeLibraryStartupOptions
{
    StartLocalFileServer=true, AllowLocalFileWrites=!sparse
};
await using var vm=await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(modules),options,default);
RamFileContract.Admission(vm,true);
foreach (var entry in vm.LibrarySelection.Modules)
{
    if(entry.Backend==RuntimeModuleBackend.Beam)
    {
        string expected=Convert.ToHexString(SHA256.HashData(Read(entry.Module)));
        if(entry.InputSha256!=expected)throw new InvalidDataException(entry.Module);
        Console.WriteLine($"image {entry.Module} {expected} {string.Join(',',entry.RegistryImports)}");
    }
    if(entry.Module is "file" or "ram_file" && entry.Backend.ToString()!=route)
        throw new InvalidOperationException("Unexpected file owner");
    if(entry.Module is "ram_file_SUITE" or "ram_file" && entry.RegistryImports.Count!=0)
        throw new InvalidOperationException("An explicit suite or RAM import is missing.");
}
string[] tests=sparse?["large_file_heavy"]:["open_modes","pread_pwrite","position","truncate","sync","get_file_and_size","large_file_errors","large_file_light"];
static Term Normalize(string path)=>Term.String(char.ToLowerInvariant(path[0])+path[1..].Replace('\\','/'));
var results=new List<Term>();
var failed=new List<string>();
foreach(string name in tests)
{
    var priv=Directory.CreateDirectory(name).FullName;
    if(sparse && File.Exists(Path.Combine(priv,"large_file_light")))throw new InvalidDataException("Unexpected skip marker");
    Exception? issue=null;
    var requests=new List<Term>();
    var device=vm.Spawn(async leader=>
    {
        while(true)
        {
            var packet=await leader.ReceiveAsync(message=>message);
            if(packet is Atom {Name:"finish"})return Nil.Value;
            if(packet is not TupleTerm { Items: [Atom {Name:"io_request"},Pid from,var reply,TupleTerm request] }
                || request is not {Items:[Atom {Name:"put_chars"}, Atom {Name:"unicode"},Atom {Name:"io_lib"},Atom {Name:"format"},Cons data]}
                || Cons.Items(data).Count()!=2 || Cons.Items(data).Any(item=>item is not (Cons or Nil)))
                throw new InvalidDataException($"Unexpected IO request {packet}");
            requests.Add(ExternalTermFormat.Decode(ExternalTermFormat.Encode(request)));
            vm.Send(from,Term.Tuple(Term.A("io_reply"),reply,Term.A("ok")));
        }
    });
    var actor=vm.Spawn(async context=>
    {
        try
        {
            LocalFileContract.Require(vm.SetGroupLeader(device.Pid,context.Self));
            var config=Term.List(Term.Tuple(Term.A("priv_dir"),Normalize(priv)),
                                 Term.Tuple(Term.A("data_dir"),Normalize(source)));
            ValueTask<Term> Call(string op,params Term[] argv)=>vm.Modules.Call(context,"ram_file_SUITE",op,argv);
            LocalFileContract.Require((await Call("init_per_testcase",Term.A(name),config)).Equals(config));
            var result=await Call(name,config);
            LocalFileContract.Require(result is Atom { Name:"ok" });
            LocalFileContract.Require((await Call("end_per_testcase",Term.A(name),config)).Equals(config));
        }
        catch(Exception e){ issue=e; }
        return Nil.Value;
    });
    var reason=await actor.Completion.WaitAsync(TimeSpan.FromMinutes(sparse?5:1));
    vm.Send(device.Pid,Term.A("finish"));
    var deviceExit=await device.Completion.WaitAsync(TimeSpan.FromSeconds(10));
    if(issue!=null || reason is not Atom {Name:"normal"} || deviceExit is not Atom {Name:"normal"})
    {
        failed.Add(name);
        Console.WriteLine($"failed {name} {reason} {deviceExit} {issue}");
    }
    else
    {
        results.Add(Term.Tuple(Term.A(name),Term.A("ok"),Cons.From(requests)));
        Console.WriteLine($"{name} ok {requests.Count} io requests");
    }
}
if(failed.Count>0)throw new InvalidDataException($"Suite failures {string.Join(',',failed)}");
if(!sparse&&!File.ReadAllBytes(Path.Combine("large_file_light","large_file_light")).AsSpan().SequenceEqual("TAG"u8))
    throw new InvalidDataException("Unexpected suite marker");
static Term Snapshot(string path)
{
    return Cons.From(Directory.EnumerateFileSystemEntries(path)
        .OrderBy(entry=>Path.GetFileName(entry),StringComparer.Ordinal)
        .Select(entry=>Term.Tuple(Term.String(Path.GetFileName(entry)),
            File.Exists(entry)?new BitString(File.ReadAllBytes(entry)):Snapshot(entry))));
}
var output=ExternalTermFormat.Encode(Term.Tuple(Cons.From(results),Snapshot(".")));
File.WriteAllBytes(args[5],output);
Console.WriteLine($"{route} {args[6]} {output.Length} {Convert.ToHexString(SHA256.HashData(output))}");
