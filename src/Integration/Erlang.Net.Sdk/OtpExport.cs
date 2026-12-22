using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

internal sealed class OtpExport(string output)
{
    private const string GeneratedPrefix = "ErlangModule_";
    private const string ResourcePrefix = "erlang.";
    private const string ResourceExtension = ".beam";

    private readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<(string Family, string Name)> requiredImages = [];
    private readonly HashSet<(string Family, string Name)> availableImages = [];

    internal void Add(string module, string path)
    {
        files.Add(module, path);
    }

    internal void Save()
    {
        foreach (var key in requiredImages)
            if (!availableImages.Contains(key))
                throw new InvalidDataException(SdkDiagnostics.MissingBeam + key.Name);
        File.WriteAllLines(Path.Combine(output, "otp-files.txt"), files.Values);
    }

    private static string Family(MetadataReader metadata, TypeDefinition catalog)
    {
        foreach (var handle in catalog.GetFields())
        {
            var field = metadata.GetFieldDefinition(handle);
            if (!metadata.StringComparer.Equals(field.Name, "Family"))
                continue;
            var literal = metadata.GetConstant(field.GetDefaultValue());
            var data = metadata.GetBlobReader(literal.Value);
            string name = data.ReadUTF16(data.Length);
            if (name.Length != 0)
                return name;
        }

        return metadata.GetString(metadata.GetAssemblyDefinition().Name);
    }

    // Inspect referenced libraries as data. Never load their code into the build process.
    internal void Collect(PEReader image, MetadataReader metadata, TypeDefinition catalog)
    {
        string family = Family(metadata, catalog);
        foreach (var handle in metadata.ManifestResources)
        {
            var resource = metadata.GetManifestResource(handle);
            string key = metadata.GetString(resource.Name);
            if (!key.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !key.EndsWith(ResourceExtension, StringComparison.Ordinal))
                continue;
            string module = key[ResourcePrefix.Length..^ResourceExtension.Length];
            string destination = Path.Combine(output, "imports", module + ResourceExtension);
            if (!resource.Implementation.IsNil || !Regex.IsMatch(module, @"\A[a-z][a-zA-Z0-9_]*\z") || !files.TryAdd(module, destination))
                throw new InvalidDataException(SdkDiagnostics.InvalidResource + key);
            var directory = image.PEHeaders.CorHeader!.ResourcesDirectory;
            var data = image.GetSectionData(directory.RelativeVirtualAddress).GetReader(0, directory.Size);
            data.Offset = checked((int)resource.Offset);
            byte[] bytes = data.ReadBytes(data.ReadInt32());
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllBytes(destination, bytes);
            availableImages.Add((family, module));
        }
        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            string name = metadata.GetString(type.Name);
            if (metadata.StringComparer.Equals(type.Namespace, "Erlang.Generated")
                && name.StartsWith(GeneratedPrefix, StringComparison.Ordinal))
                requiredImages.Add((family, name[GeneratedPrefix.Length..]));
        }
    }
}
