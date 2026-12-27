using System.Security.Cryptography;
using System.Text.Json;
using static InventoryModel;

internal sealed class DistributionFiles
{
    private const string OriginalRoot = "src/Otp/Original";

    internal Dictionary<string, string> Images { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> Sources { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> VendorImages { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> VendorSources { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> VendorDescriptors { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> InputSyntax { get; } = new(StringComparer.Ordinal);

    internal static DistributionFiles Load(string repository, string oracle, Capture capture)
    {
        var result = new DistributionFiles();
        var catalogs = new Dictionary<string, string>(StringComparer.Ordinal);
        string root = Path.Combine(repository, OriginalRoot);
        foreach (string package in Directory.EnumerateDirectories(root, "*.Beam", SearchOption.AllDirectories))
        {
            string directory = Path.Combine(package, "Otp");
            using var catalog = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(package, "catalog.json")));
            if (catalog.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in catalog.RootElement.EnumerateArray())
                    catalogs.Add(item.GetProperty("Name").GetString()!, item.GetProperty("Sha256").GetString()!);
            }
            else
            {
                foreach (var item in catalog.RootElement.GetProperty("Images").EnumerateObject())
                    catalogs.Add(item.Name, item.Value.GetString()!);
            }

            foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                switch (Path.GetExtension(path))
                {
                    case ".beam":
                        result.VendorImages.Add(name, Relative(repository, path));
                        break;
                    case ".erl":
                        result.VendorSources.Add(name, Relative(repository, path));
                        break;
                    case ".app":
                        result.VendorDescriptors.Add(name, Relative(repository, path));
                        break;
                    case ".asn1":
                        result.InputSyntax.TryAdd(name, Relative(repository, path));
                        break;
                }
            }
        }
        if (!Sorted(catalogs.Keys).SequenceEqual(Sorted(result.VendorImages.Keys)))
            throw new InvalidDataException(InventoryDiagnostics.OriginalCatalog);

        var library = Path.Combine(oracle, "lib");
        var files = Directory.EnumerateFiles(library, "*.beam", SearchOption.AllDirectories).Select(path => Relative(oracle, path));
        if (!Sorted(files).SequenceEqual(Sorted(capture.Modules.Concat(capture.Supplementary).Select(row => row.Beam))))
            throw new InvalidDataException(InventoryDiagnostics.Admission);
        var directories = Directory.EnumerateDirectories(library).Select(path => Relative(oracle, path));
        if (!Sorted(directories).SequenceEqual(Sorted(capture.Applications.Select(app => app.Directory))))
            throw new InvalidDataException(InventoryDiagnostics.Admission);
        foreach (var image in capture.Modules.Concat(capture.Supplementary))
        {
            string path = Path.Combine(oracle, image.Beam);
            if (Digest(path) != image.Sha256)
                throw new InvalidDataException(InventoryDiagnostics.FileMismatch(image.Beam));
            if (result.VendorImages.TryGetValue(image.Name, out string? vendor))
            {
                if (catalogs[image.Name] != image.Sha256 || Digest(Path.Combine(repository, vendor)) != image.Sha256)
                    throw new InvalidDataException(InventoryDiagnostics.FileMismatch(vendor));
            }
        }
        if (result.VendorImages.Keys.Except(capture.Modules.Concat(capture.Supplementary).Select(row => row.Name)).Any())
            throw new InvalidDataException(InventoryDiagnostics.OriginalCatalog);
        foreach (Image image in capture.Modules)
        {
            if (result.VendorImages.TryGetValue(image.Name, out string? vendor))
                result.Images.Add(image.Name, Path.Combine(repository, vendor));
        }
        foreach (var app in capture.Applications)
        {
            if (app.Descriptor is not null && result.VendorDescriptors.TryGetValue(app.Name, out string? descriptor)
                && Digest(Path.Combine(oracle, app.Descriptor)) != Digest(Path.Combine(repository, descriptor)))
                throw new InvalidDataException(InventoryDiagnostics.FileMismatch(descriptor));
            string src = Path.Combine(oracle, app.Directory, "src");
            if (!Directory.Exists(src))
                continue;
            foreach (var path in Directory.EnumerateFiles(src, "*.erl", SearchOption.AllDirectories))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                result.Sources.Add(name, Relative(oracle, path));
                if (result.VendorSources.TryGetValue(name, out string? source)
                    && Digest(path) != Digest(Path.Combine(repository, source)))
                    throw new InvalidDataException(InventoryDiagnostics.FileMismatch(source));
            }
        }

        return result;
    }

    internal static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    internal static string Digest(string path)
    {
        using var stream = File.OpenRead(path);

        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
