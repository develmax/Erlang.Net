using System.Security.Cryptography;
using Erlang;
using Erlang.Tests;

internal static class Replay
{
    private static void CheckIsolation(bool stripped)
    {
        string folder = AppContext.BaseDirectory;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            string? name = assembly.GetName().Name;
            if (name?.StartsWith("Erlang.", StringComparison.Ordinal) != true)
                continue;
            if (!Path.GetFullPath(assembly.Location).Equals(Path.Combine(folder, name + ".dll"), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected assembly location for " + name);
            if (stripped && (name == "Erlang.Runtime.Beam" ||
                assembly.GetManifestResourceNames().Any(image => image.EndsWith(".beam", StringComparison.OrdinalIgnoreCase)
                    || image.StartsWith("Erlang.Runtime.PinnedOtp.", StringComparison.Ordinal))))
                throw new InvalidDataException("Original engine or resources in " + name);
        }
        if (!stripped)
            return;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PATH"))
            || Directory.EnumerateFiles(folder, "*.beam", SearchOption.AllDirectories).Any()
            || Directory.EnumerateFiles(folder, "Erlang.Runtime.Beam.dll", SearchOption.AllDirectories).Any()
            || typeof(Replay).Assembly.GetManifestResourceNames().Length != 0)
            throw new InvalidDataException("The standalone replay must have an empty PATH and no BEAM resources");
    }

    private static async Task Main(string[] args)
    {
        if (!OperatingSystem.IsWindows() || args is not [var route, var fixtures, var imageRoot])
            throw new ArgumentException("Expected Windows and a replay route, fixture directory and image directory");
        if (route is not ("Managed" or "Beam" or "Stripped"))
            throw new ArgumentException("Unknown route");

        bool stripped = route == "Stripped";
        CheckIsolation(stripped);
        Func<string, byte[]>? image = route == "Beam"
            ? module => File.ReadAllBytes(Path.Combine(imageRoot, module + ".beam"))
            : null;

        if (image is null)
        {
            await DiskReaderChecks.Refusals();
            await DiskServiceChecks.Refusals();
            await SafeSupervisorChecks.Refusals();
            Console.WriteLine($"PASS {route} explicit profiles and refusals");
        }

        async Task Verify(string stem, Func<byte[], Task<byte[]>> exercise)
        {
            string file = stem + ".etf";
            byte[] expected = File.ReadAllBytes(Path.Combine(fixtures, file));
            byte[] actual = await exercise(expected);
            File.WriteAllBytes(file, actual);
            if (!expected.AsSpan().SequenceEqual(actual))
                throw new InvalidDataException($"Different ETF for {stem}");
            Console.WriteLine($"PASS {route} {stem} {actual.Length} bytes {Convert.ToHexString(SHA256.HashData(actual))}");
        }

        await Verify("disk_reader_contract", data => DiskReaderContract.Replay(data, image));
        await Verify("disk_service_contract", data => DiskServiceContract.Replay(data, image));
        string[] profiles = image is null ? ["environment", "controller", "owners"] : ["owners"];
        foreach (string mode in profiles)
            await Verify("kernel_safe_" + mode, data => SafeSupervisorContract.Replay(mode, data, image));

        if (image is null)
        {
            await StartupEnvironmentChecks.EnvironmentSelection();
            await InitArgumentChecks.Check();
            await InitProtocolChecks.Boundaries();
            Console.WriteLine($"PASS {route} startup environment and initializer boundaries");
        }
        else
        {
            await InitProtocolChecks.Original();
            await InitReplay.Run();
            Console.WriteLine("PASS Beam initializer requests and mixed controller");
        }
        CheckIsolation(stripped);
    }
}
