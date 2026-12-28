using System.Diagnostics;
using System.Security.Cryptography;
using Erlang;
using Erlang.Tests;

string mode=args[0], source=args[1], name=args[2];
bool split=name=="api_eq_1";
string? algorithm=split?args[4]:null;
const string suite="rand_SUITE";
if (mode is not ("Managed" or "Beam") || name is not ("uniform_real_conv" or "api_eq" or "api_eq_1" or "exsp_jump_api"))
    throw new InvalidDataException("Unreviewed callback");
if (split && algorithm is not ("default" or "exsss" or "exrop" or "exsp" or "exs1024s" or "exs64" or "exsplus" or "exs1024" or "exro928ss"))
    throw new InvalidDataException("Unreviewed generator");
byte[] Read(string module)
{
    var b=File.ReadAllBytes(Path.Combine(source,module+".beam"));
    if (Convert.ToHexString(SHA256.HashData(b))!=RandContractNames.Images[module]) throw new InvalidDataException(module);
    return b;
}
var tests=File.ReadAllBytes(args[3]);
if (Convert.ToHexString(SHA256.HashData(tests))!=(split?"590E273D5B5946458685820294B01BA5660EF63407777DEDCEC5C2BECD931873":"7DD5039725A8E15F23FB05EBFFE3E55095A591364ED653CF434CB6BA12821EAD"))
    throw new InvalidDataException("Unrecognized suite");
var modules=RandContract.Selection(mode=="Beam" ? Read : null).ToList();
if (mode=="Managed")
    modules.AddRange(RandContract.IoSupport(Read));
modules.Add(RuntimeModuleSelection.BeamWithRegistryImports(suite,tests,["erlang","io","io_lib","lists","math","rand"]));
await using var vm=await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(modules));
var choice=vm.LibrarySelection.Modules.Single(item=>item.Module=="rand");
RandContract.Require(choice.RegistryImports.Count==0 && (choice.Backend == RuntimeModuleBackend.Managed)==(mode=="Managed"));
int outputs=0;
var device=vm.Spawn(async actor=>
{
  while(true)
  {
    var msg=await actor.ReceiveAsync(value=>value);
    if (msg is Atom {Name:"done"}) return Nil.Value;
    if (msg is not TupleTerm {Items: [Atom {Name:"io_request"}, Pid from, var key, var request]}) throw new InvalidDataException("Not an I/O request");
    outputs++;
    Console.WriteLine($"{mode} {name} output {outputs} {DateTime.UtcNow:O}");
    vm.Send(from, Term.Tuple(Term.A("io_reply"),key,Term.A("ok")));
  }
});
var watch=Stopwatch.StartNew();
Term? result=null;
Exception? error=null;
var worker=vm.Spawn(async caller=>
{
    try {
        RandContract.Require(vm.SetGroupLeader(device.Pid,caller.Self));
        Term input=split ? await vm.Modules.Call(caller,"rand","seed",Term.A(algorithm!),Term.Tuple(Term.I(1),Term.I(2),Term.I(3))) : Nil.Value;
        result=await vm.Modules.Call(caller,suite,name,input);
    } catch(Exception e) { error=e; }
    return Nil.Value;
});
var reason=await worker.Completion.WaitAsync(TimeSpan.FromSeconds(180));
vm.Send(device.Pid,Term.A("done"));
RandContract.Require(await device.Completion is Atom {Name:"normal"});
Console.WriteLine($"{mode} {name} {watch.ElapsedMilliseconds}ms result={result} reason={reason} io={outputs}");
if (error!=null) throw new InvalidOperationException($"Callback failed {name} {error}",error);
RandContract.Require(reason is Atom {Name:"normal"} && result is Atom {Name:"ok"});
