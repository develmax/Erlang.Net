using Erlang;
using Erlang.Tests;
using System.Security.Cryptography;

string route=args[0];
if (!OperatingSystem.IsWindows() || route is not ("Managed" or "Pure"))
    throw new InvalidOperationException("Unexpected route or host");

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
await ZlibBackendChecks.Refusals();
foreach (var name in new[]{"zlib_contract","zlib_lifetime"})
{
    var fixture=File.ReadAllBytes(Path.Combine(args[1],name+".etf"));
    var bytes=name=="zlib_contract"?await ZlibContract.Replay(fixture):await ZlibContract.Lifetime(fixture);
    File.WriteAllBytes(name+".etf",bytes);
    Console.WriteLine($"{route} {name} {bytes.Length} {Convert.ToHexString(SHA256.HashData(bytes))}");
}
Check();
