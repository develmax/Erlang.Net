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
byte[] Image(string name) => File.ReadAllBytes(Path.Combine(name=="io"?args[3]:args[4],name+".beam"));
byte[] fixture=File.ReadAllBytes(args[1]);
if(args.Length>7&&args[7]=="position")
{
    var relative = await LocalFileContract.Relative(fixture, managed?null:Image);
    File.WriteAllBytes(route+"-relative.etf",relative);
    Console.WriteLine($"{route} position {relative.Length} {Convert.ToHexString(SHA256.HashData(relative))}");
    Check();
    return;
}
if (managed) await CompressedFileBackendChecks.Refusals();
if(args.Length < 8 || args[7] is "all" or "basic")
{
    var actual = await CompressedFileContract.Replay(fixture,managed?null:Image);
    File.WriteAllBytes(route+".etf",actual);
    Console.WriteLine($"{route} {actual.Length} {Convert.ToHexString(SHA256.HashData(actual))}");
}
if(args.Length < 8 || args[7] is "all" or "life")
{
    var life = await CompressedFileContract.Lifetime(File.ReadAllBytes(args[5]),managed?null:Image);
    File.WriteAllBytes(route+"-lifetime.etf",life);
    Console.WriteLine($"{route} lifecycle {life.Length} {Convert.ToHexString(SHA256.HashData(life))}");
}
if(args.Length < 8 || args[7] is "all" or "control")
{
    var control = await CompressedFileContract.Control(File.ReadAllBytes(args[6]),managed?null:Image);
    File.WriteAllBytes(route+"-control.etf",control);
    Console.WriteLine($"{route} control {control.Length} {Convert.ToHexString(SHA256.HashData(control))}");
}
Check();
