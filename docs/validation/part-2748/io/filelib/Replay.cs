using System.Security.Cryptography;
using Erlang;
using Erlang.Tests;

string mode = args[0];
bool pure = mode == "Pure";
void Check()
{
    if (!pure)
    {
        if (!string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location), args[1], StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected Release runtime");
        return;
    }
    string path = AppContext.BaseDirectory;
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PATH"))
        || Directory.EnumerateFiles(path, "*.beam", SearchOption.AllDirectories).Any()
        || Directory.EnumerateFiles(path, "Erlang.Runtime.Beam.dll", SearchOption.AllDirectories).Any()
        || AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetName().Name == "Erlang.Runtime.Beam")
        || typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(name =>
            name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)))
        throw new InvalidOperationException("Unexpected OTP image, engine, pinned resources or executable search path");
}
Check();
byte[]? image = mode == "Beam" ? File.ReadAllBytes(args[2]) : null;
var location = Path.GetFullPath("..");
var input = File.ReadAllBytes(Path.Combine(location,"filelib_contract.etf"));
if (Convert.ToHexString(SHA256.HashData(input)) != FilelibContractNames.FixtureHash)
    throw new InvalidDataException("Unexpected fixture hash");
var output = await FilelibContract.Replay(input, image);
File.WriteAllBytes(Path.Combine(location,$"{mode}-filelib_contract.etf"), output);
Console.WriteLine($"{mode} {output.Length} {Convert.ToHexString(SHA256.HashData(output))}");
await Host.Run(mode, image);
await FilelibContract.Files(image);
if (image is null)
    await FilelibContract.Refusals();
Check();
