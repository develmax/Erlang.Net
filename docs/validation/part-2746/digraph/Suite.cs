using Erlang;
using Erlang.Tests;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

var (source,work,release,selection) = (args[0],args[1],args[2],args[3]);
if (!string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),release,StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Unexpected runtime");
string[] dependencies = ["erlang","ets","lists","queue"];
string[] algorithmDependencies = ["digraph","erlang","ets","lists","sets"];
string[] suiteNames = ["digraph_SUITE","digraph_utils_SUITE"];
var modules = dependencies.Append("sets").Select(RuntimeModuleSelection.Managed).ToList();
var graph = selection is "Managed" or "ManagedGraph";
var algorithms = selection is "Managed" or "ManagedUtils";
var paired = await DigraphContract.Replay(
    File.ReadAllBytes(Path.Combine(work, "digraph_contract.etf")),
    graph ? null : File.ReadAllBytes(Path.Combine(source, "digraph.beam")),
    algorithms ? null : File.ReadAllBytes(Path.Combine(source, "digraph_utils.beam")));
File.WriteAllBytes(Path.Combine(work, selection + "-contract.etf"), paired);
void Choose(string name, bool managed, string[] required)
{
    modules.Add(managed ? RuntimeModuleSelection.Managed(name,required)
        : RuntimeModuleSelection.Beam(name, File.ReadAllBytes(Path.Combine(source,name+".beam")),required));
}
Choose("digraph",graph,dependencies);
Choose("digraph_utils",algorithms,algorithmDependencies);
modules.Add(RuntimeModuleSelection.BeamWithRegistryImports("io", File.ReadAllBytes(Path.Combine(source,"io.beam")),["erlang","lists"]));
modules.Add(RuntimeModuleSelection.Beam(suiteNames[0], File.ReadAllBytes(Path.Combine(work,suiteNames[0]+".beam")),
    ["digraph","erlang","io","lists"]));
modules.Add(RuntimeModuleSelection.Beam(suiteNames[1], File.ReadAllBytes(Path.Combine(work,suiteNames[1]+".beam")),
    ["digraph","digraph_utils","erlang","lists"]));
await using var vm = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(modules));
foreach (var (name,backend,count) in new[] { ("digraph",graph,34),("digraph_utils",algorithms,18) })
{
    var receipt = vm.LibrarySelection.Modules.Single(m => m.Module == name);
    if ((receipt.Backend == RuntimeModuleBackend.Managed) != backend || receipt.RegistryImports.Count != 0
        || receipt.Exports.Count(e => e.Name != "module_info") != count
        || backend && (receipt.ManagedAssemblies.Count == 0 || receipt.InputSha256 != null)
        || !backend && receipt.InputSha256 != Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(source,name+".beam")))))
        throw new InvalidOperationException("Unexpected graph selection");
}
int passed = 0;
bool failed = false;
var expected = File.ReadAllBytes(Path.Combine(work,"suite.etf"));
var result = new List<Term>();
foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(expected)))
{
    string module = ((Atom)row.Items[0]).Name;
    var init = await Call(module,"init_per_suite",Nil.Value);
    if (init is not Nil)
        throw new InvalidOperationException("Suite setup failed");
    var actual = new List<Term>();
    foreach (TupleTerm test in Cons.Items(row.Items[1]))
    {
        if (test.Items[1] is Cons)
        {
            var start = await Call(module,"init_per_group",test.Items[0],init);
            if (start is not Nil)
                throw new InvalidOperationException("Group setup failed");
            var rows = new List<Term>();
            foreach (TupleTerm nested in Cons.Items(test.Items[1]))
                rows.Add(await Execute(nested));
            if (await Call(module,"end_per_group",test.Items[0],start) is not Nil)
                throw new InvalidOperationException("Group cleanup failed");
            actual.Add(Term.Tuple(test.Items[0],Cons.From(rows)));
        }
        else
            actual.Add(await Execute(test));
    }
    if (await Call(module,"end_per_suite",init) is not Atom { Name:"ok" })
        throw new InvalidOperationException("Suite cleanup failed");
    result.Add(Term.Tuple(row.Items[0],Cons.From(actual)));

    async Task<Term> Execute(TupleTerm entry)
    {
        Term value = await Call(module,((Atom)entry.Items[0]).Name,init);
        Console.WriteLine($"{selection} {module} {entry.Items[0]} {value}");
        if (value.Equals(entry.Items[1]) && value is Atom { Name:"ok" })
            passed++;
        else
            failed = true;

        return Term.Tuple(entry.Items[0],value);
    }
}
var observed = ExternalTermFormat.Encode(Cons.From(result));
File.WriteAllBytes(Path.Combine(work,selection + "-suite.etf"),observed);
Console.WriteLine($"{selection} {passed}/21 SHA-256 {Convert.ToHexString(SHA256.HashData(observed))}");
return !failed && passed == 21 && observed.SequenceEqual(expected) ? 0 : 1;

async Task<Term> Call(string module, string function, params Term[] args)
{
    Term? value = null;
    Exception? failure = null;
    var worker = vm.Spawn(async context =>
    {
        try
        {
            value = await vm.Modules.Call(context,module,function,args);
        }
        catch (ErlangException error)
        {
            value = Term.Tuple(Term.A(error.ExceptionClass),error.Reason,error.StackTraceTerm);
        }
        catch (Exception error)
        {
            failure = error;
        }
        return Term.A("ok");
    });
    var exit = await worker.Completion.WaitAsync(TimeSpan.FromMinutes(2));
    if (failure != null)
        ExceptionDispatchInfo.Capture(failure).Throw();
    if (exit is not Atom { Name:"normal" } || value is null)
        throw new InvalidOperationException($"Unexpected exit in {module}:{function}");

    return value;
}
