using System.Reflection;
using System.Text.Json;
using Erlang;
using static InventoryModel;

internal sealed record GeneratedRegistrations(string ManifestSha256, Dictionary<string, GeneratedRegistrations.Entry> Modules)
{
    internal sealed record Entry(string Family, string Path, string Sha256);

    private const string Manifest = "tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json";
    private const string ModuleDirectory = "src/Otp/Managed/Erlang.Otp.Stdlib/Generated/DirectOtp/";
    private const string TypePrefix = "Erlang.DirectOtp_";
    private const string ModuleSuffix = "Modules";
    private const string RegistrationMethod = "Register";

    private static readonly string[] Shared =
    [
        ModuleDirectory + "DirectOtpCatalog.cs",
        ModuleDirectory + "DirectOtpTerms.cs",
        "src/Runtime/Erlang.Runtime.Core/Modules/DirectOtpModuleNames.cs"
    ];

    internal static GeneratedRegistrations ReadManifest(
        string repository,
        Baseline baseline,
        Capture capture,
        DistributionFiles files,
        RegistrationCapture selections
    )
    {
        string path = System.IO.Path.Combine(repository, Manifest);
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var data = document.RootElement;
        if (data.GetProperty("Commit").GetString() != baseline.Commit
            || "OTP-" + data.GetProperty("Otp").GetString() != baseline.Tag)
            throw new InvalidDataException(InventoryDiagnostics.FileMismatch(Manifest));

        var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string key in new[] { "GeneratorInputs", "Outputs" })
        {
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement row in data.GetProperty(key).EnumerateArray())
            {
                string file = row.GetProperty("Path").GetString()!;
                string hash = row.GetProperty("Sha256").GetString()!;
                if (!unique.Add(file) || !SafeRelative(file) || DistributionFiles.Digest(System.IO.Path.Combine(repository, file)) != hash)
                    throw new InvalidDataException(InventoryDiagnostics.FileMismatch(file));
                if (key == "Outputs")
                    outputs.Add(file, hash);
            }
        }

        var images = capture.Modules.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var modules = new Dictionary<string, Entry>(StringComparer.Ordinal);
        Assembly stdlib = typeof(IoLibrary).Assembly;
        string assemblyName = stdlib.GetName().Name!;
        foreach (JsonProperty family in data.EnumerateObject().Where(k => k.Name.EndsWith(ModuleSuffix, StringComparison.Ordinal)))
        {
            string group = family.Name[..^ModuleSuffix.Length];
            if (family.Value.GetArrayLength() != data.GetProperty(group + "ModuleCount").GetInt32())
                throw new InvalidDataException(InventoryDiagnostics.FileMismatch(family.Name));
            foreach (JsonElement row in family.Value.EnumerateArray())
            {
                JsonElement input = row.GetProperty("Input");
                string name = input.GetProperty("Module").GetString()!;
                string source = input.GetProperty("Source").GetString()!;
                string generated = row.GetProperty("Generated").GetString()!;
                string hash = row.GetProperty("GeneratedSha256").GetString()!;
                Type? implementation = stdlib.GetType(TypePrefix + name);
                string[] exports = Sorted(input.GetProperty("Exports").EnumerateArray().Select(item => item.GetString()!));
                string[] functions = Sorted(row.GetProperty("Functions").EnumerateArray().Select(item => item.GetProperty("Mfa").GetString()!));

                // The manifest identifies the translation. Also require the original image,
                // an actual compiled entry point and the observed strict startup selection.
                if (!images.TryGetValue(name, out Image? image)
                    || !files.VendorSources.TryGetValue(name, out string? original) || original != source
                    || DistributionFiles.Digest(System.IO.Path.Combine(repository, original)) != input.GetProperty("Sha256").GetString()
                    || !files.VendorImages.TryGetValue(name, out string? beam) || beam != input.GetProperty("Image").GetString()
                    || image.Sha256 != input.GetProperty("ImageSha256").GetString()
                    || generated != ModuleDirectory + "DirectOtp_" + name + ".cs"
                    || !outputs.Remove(generated, out string? expected) || expected != hash
                    || implementation?.GetMethod(RegistrationMethod, BindingFlags.Static | BindingFlags.NonPublic, [typeof(ModuleRegistry)])?.ReturnType != typeof(void)
                    || !selections.Strict.Modules.Contains(name, StringComparer.Ordinal)
                    || !selections.Assemblies.TryGetValue(name, out string[]? owners) || !owners.Contains(assemblyName, StringComparer.Ordinal)
                    || !image.Api.SequenceEqual(exports) || !functions.SequenceEqual(exports)
                    || !exports.All(mfa => selections.Managed.Contains($"{name}:{mfa}")))
                    throw new InvalidDataException(InventoryDiagnostics.FileMismatch(name));
                modules.Add(name, new(family.Name, generated, hash));
            }
        }

        var compiled = stdlib.DefinedTypes.Where(t => !t.IsNested && t.FullName?.StartsWith(TypePrefix, StringComparison.Ordinal) == true)
            .Select(t => t.FullName![TypePrefix.Length..]);
        if (modules.Count == 0 || !modules.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(compiled)
            || !outputs.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(Shared))
            throw new InvalidDataException(InventoryDiagnostics.FileMismatch(Manifest));

        return new(DistributionFiles.Digest(path), modules);
    }

    private static bool SafeRelative(string file) =>
        (file.StartsWith("src/", StringComparison.Ordinal) || file.StartsWith("tools/", StringComparison.Ordinal))
        && !file.Contains('\\') && !file.Contains(':') && file.Split('/').All(p => p is not ("" or "." or ".."));
}
