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
var bytes=await LocalFileContract.Relative(fixture,managed?null:Image);
File.WriteAllBytes(route+".etf",bytes);
Console.WriteLine($"{route} 68 marks {bytes.Length} {Convert.ToHexString(SHA256.HashData(bytes))}");
Check();
