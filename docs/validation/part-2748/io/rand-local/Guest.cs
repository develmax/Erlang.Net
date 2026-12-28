using System.Security.Cryptography;
using Erlang;
using Erlang.Tests;

const string name="rand_guest";
string stdlib=args[0];
string release=args[1];
if(!string.Equals(release,Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Wrong release");
byte[] Read(string module) {
    var b=File.ReadAllBytes(Path.Combine(stdlib,module+".beam"));
    if(Convert.ToHexString(SHA256.HashData(b))!=RandContractNames.Images[module]) throw new InvalidDataException(module);
    return b;
}
var image=File.ReadAllBytes(name+".beam");
var oracle=File.ReadAllBytes(name+".etf");
if(Convert.ToHexString(SHA256.HashData(image))!="F5309830ACD017A0A574387E404B957B5D02C410E946848CC55E7F06A2DF155B"
    || Convert.ToHexString(SHA256.HashData(oracle))!="614C4ACB9AAE433199D953021B012BE223A5A1FBA21C8BEC6E740BF035EB0D01")
    throw new InvalidDataException("Unexpected guest fixture");
foreach (var mode in new[]{"Managed","Beam"})
{
    var modules=RandContract.Selection(mode=="Beam"?Read:null).ToList();
    modules.Add(RuntimeModuleSelection.Beam(name,image,["erlang","rand"]));
    await using var vm=await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(modules));
    var entry=vm.LibrarySelection.Modules.Single(item=>item.Module=="rand");
    RandContract.Require((entry.Backend==RuntimeModuleBackend.Managed)==(mode=="Managed") && entry.RegistryImports.Count==0);
    await RandContract.Exercise(vm,async caller=>{
        var result=await vm.Modules.Call(caller,name,"run");
        var bytes=ExternalTermFormat.Encode(result);
        File.WriteAllBytes(mode+".etf",bytes);
        RandContract.Require(oracle.SequenceEqual(bytes));
        Console.WriteLine($"{mode} {bytes.Length} {Convert.ToHexString(SHA256.HashData(bytes))}");
    });
}
