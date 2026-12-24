using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;

internal static class ReleaseArchives
{
    private static readonly string[] Targets = ["win-x64", "linux-x64", "osx-arm64", "osx-x64"];
    private const string StandaloneFolder = "artifacts/standalone";
    private const string DistributionFolder = "artifacts/delivery";
    private const string Assets = "artifacts/release";

    private static string Archive(string version, string rid, string suffix) =>
        $"Erlang.Net.Tool-{version}{suffix}-{rid}" + (rid.StartsWith("win-") ? ".zip" : ".tar.gz");

    internal static void Standalone(string version, string rid)
    {
        if (!Targets.Contains(rid) || rid != RuntimeInformation.RuntimeIdentifier)
            throw new InvalidDataException(DeliveryErrors.Integrity + ": " + rid);
#if NET11_0
        const string suffix = "-net11.0";
#else
        const string suffix = "";
#endif
        const string stage = "artifacts/compiler" + suffix;
        const string extracted = "artifacts/unpacked" + suffix;
        if (Directory.Exists(stage) || Directory.Exists(extracted))
            throw new IOException(DeliveryErrors.Dirty + stage);
        Directory.CreateDirectory(StandaloneFolder);
        Distribution.Stamp(
            version,
            () =>
        {
            Distribution.Run(["dotnet", "publish", "tools/Build/Erlang.Tool/Erlang.Tool.csproj",
                "-c", "Release", "-r", rid, "--self-contained", "true", "-p:PackAsTool=false",
                "-p:PublishTrimmed=false", "-p:Version=" + version, "-m:1", "-o", stage]);
        }
        );
        File.Copy("LICENSE", stage + "/LICENSE");
        Directory.CreateDirectory(stage + "/licenses");
        foreach (string notice in Directory.GetFiles("licenses", "*.txt"))
            if (!Path.GetFileName(notice).Equals("LICENSE.local.txt", StringComparison.OrdinalIgnoreCase))
                File.Copy(notice, Path.Combine(stage, "licenses", Path.GetFileName(notice)));
        string path = Path.Combine(StandaloneFolder, Archive(version, rid, suffix));
        Directory.CreateDirectory(extracted);
        if (OperatingSystem.IsWindows())
        {
            ZipFile.CreateFromDirectory(stage, path);
            ZipFile.ExtractToDirectory(path, extracted);
        }
        else
        {
            using (var output = new GZipStream(File.Create(path), CompressionLevel.Optimal))
                TarFile.CreateFromDirectory(stage, output, false);
            using var input = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
            TarFile.ExtractToDirectory(input, extracted, false);
        }
        string executable = Path.GetFullPath(Path.Combine(extracted, OperatingSystem.IsWindows() ? "Erlang.Tool.exe" : "Erlang.Tool"));
        if (!File.Exists(Path.Combine(extracted, OperatingSystem.IsWindows() ? "coreclr.dll" :
            OperatingSystem.IsMacOS() ? "libcoreclr.dylib" : "libcoreclr.so")))
            throw new InvalidDataException(DeliveryErrors.Integrity + ": " + path);
        var work = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(work.FullName, "answer.erl"), "-module(answer).\n-export([value/0]).\nvalue() -> 42.\n");
            Distribution.Run([executable, "compile-beam", "answer.erl", "answer.beam"], work.FullName);
            Distribution.Run([executable, "compile", "answer.erl", "answer.g.cs"], work.FullName);
            var beam = File.ReadAllBytes(Path.Combine(work.FullName, "answer.beam"));
            if (!beam.AsSpan().StartsWith("FOR1"u8) || !beam.AsSpan(8).StartsWith("BEAM"u8) ||
                !File.ReadAllText(Path.Combine(work.FullName, "answer.g.cs")).Contains("answer"))
                throw new InvalidDataException(DeliveryErrors.Integrity + ": " + path);
            Console.WriteLine($"PASS extracted {rid} compiler: BEAM and C#");
        }
        finally
        {
            work.Delete(true);
        }
    }

    internal static void Collect(string version)
    {
        ReleasePlan.Verify(DistributionFolder, version);
        if (Directory.Exists(Assets))
            throw new IOException(DeliveryErrors.Dirty + Assets);
        Directory.CreateDirectory(Assets);
        foreach (var suffix in new[] { "", "-net11.0" })
            foreach (var rid in Targets)
            {
                string file = Archive(version, rid, suffix);
                File.Copy(Path.Combine(StandaloneFolder, file), Path.Combine(Assets, file));
            }
        foreach (string file in new[] { "packages.json", "publish-order.txt", "marketplace.json",
            $"Erlang.Net.VSCode-{version}.vsix", $"Erlang.Net.VisualStudio-{version}.vsix" })
            File.Copy(Path.Combine(DistributionFolder, file), Path.Combine(Assets, file));
        foreach (var kind in new[] { "NuGet", "Symbols" })
        {
            string pattern = kind == "NuGet" ? "*.nupkg" : "*.snupkg";
            using var archive = ZipFile.Open($"{Assets}/Erlang.Net-{kind}-{version}.zip", ZipArchiveMode.Create);
            foreach (string file in Directory.GetFiles(DistributionFolder + "/nuget", pattern).Order(StringComparer.Ordinal))
                archive.CreateEntryFromFile(file, Path.GetFileName(file), CompressionLevel.NoCompression);
        }
        ReleasePlan.WriteChecksums(Assets);
        string bundle = $"artifacts/Erlang.Net-{version}.zip";
        ZipFile.CreateFromDirectory(
            Assets,
            bundle,
            CompressionLevel.NoCompression,
            false
        );
        File.Move(bundle, Path.Combine(Assets, Path.GetFileName(bundle)));
        ReleasePlan.WriteChecksums(Assets);
    }
}
