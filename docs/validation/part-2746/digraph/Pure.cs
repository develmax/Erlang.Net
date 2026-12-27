using Erlang;
using Erlang.Tests;

static void CheckEnvironment()
{
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PATH")))
        throw new InvalidOperationException("Expected an empty executable search path");
    if (typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Any(name =>
        name.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal)))
        throw new InvalidOperationException("Found pinned OTP resources");
    if (Directory.EnumerateFiles(AppContext.BaseDirectory, "Erlang.Runtime.Beam.dll", SearchOption.AllDirectories).Any()
        || Directory.EnumerateFiles(AppContext.BaseDirectory, "*.beam", SearchOption.AllDirectories).Any()
        || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Erlang.Runtime.Beam"))
        throw new InvalidOperationException("Found a BEAM image or engine");
}

CheckEnvironment();
await EtsTraversalOrderChecks.Run();
var observations = await DigraphContract.Replay(File.ReadAllBytes(args[0]), null, null);
CheckEnvironment();
File.WriteAllBytes(args[1], observations);
Console.WriteLine("Passed the managed ETS and graph contracts in the stripped runtime.");
