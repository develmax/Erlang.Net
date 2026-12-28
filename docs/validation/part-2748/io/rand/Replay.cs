using Erlang;
using Erlang.Tests;
using System.Security.Cryptography;

string route=args[0];
if (!OperatingSystem.IsWindows() || route is not ("Managed" or "Pure" or "Beam"))
    throw new InvalidOperationException("Unexpected route or host");
var managed=route is "Managed" or "Pure";
void Check()
{
    if (route!="Pure")
    {
        if (!string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),args[2],StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Runtime mismatch");
        return;
    }
    string path=AppContext.BaseDirectory;
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PATH"))
        || Directory.EnumerateFiles(path, "*.beam", SearchOption.AllDirectories).Any()
        || Directory.EnumerateFiles(path, "Erlang.Runtime.Beam.dll", SearchOption.AllDirectories).Any()
        || AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetName().Name == "Erlang.Runtime.Beam")
        || typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(name =>
            name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)))
        throw new InvalidOperationException("Unexpected OTP image, engine, pinned resources or executable search path");
}
Check();
byte[] Image(string module)
{
    var bytes=File.ReadAllBytes(Path.Combine(args[3],module+".beam"));
    if (Convert.ToHexString(SHA256.HashData(bytes))!=RandContractNames.Images[module])
        throw new InvalidDataException("Different original image for "+module);
    return bytes;
}

byte[] Read(string name) => File.ReadAllBytes(Path.Combine(args[1],name+".etf"));
void Save(string name, byte[] bytes)
{
    File.WriteAllBytes(name+".etf",bytes);
    Console.WriteLine($"{route} {name} {bytes.Length} {Convert.ToHexString(SHA256.HashData(bytes))}");
}

if (managed)
    Save("re_global_capture",await GlobalCaptureChecks.Replay(Read("re_global_capture")));
Save("rand_contract",await RandContract.Replay(Read("rand_contract"),managed?null:Image));
Save("rand_lifetime",await RandContract.Lifetime(Read("rand_lifetime"),managed?null:Image));
Save("rand_interrupt",await RandContract.Interrupt(Read("rand_interrupt"),managed?null:Image));
Check();
