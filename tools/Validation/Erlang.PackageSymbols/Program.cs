using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

if (args.Length == 0)
    throw new ArgumentException("Supply one or more package directories.");

foreach (string folder in args)
{
    int pairs = 0;
    int matched = 0;
    var archives = Directory.GetFiles(folder, "*.nupkg");
    if (archives.Length == 0)
        throw new InvalidDataException(folder);

    foreach (string file in archives)
    {
        using var package = ZipFile.OpenRead(file);
        var assemblies = package.Entries.Where(entry =>
            entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            && (entry.Name.StartsWith("Erlang.", StringComparison.Ordinal) || entry.FullName.StartsWith("lib/", StringComparison.Ordinal))
            && entry.Name is not ("Microsoft.CodeAnalysis.dll" or "Microsoft.CodeAnalysis.CSharp.dll" or "Erlang.Beam.Zlib.dll" or "Erlang.Nif.WindowsVariadic.dll")).ToArray();
        if (assemblies.Length == 0)
            continue;

        using var symbols = ZipFile.OpenRead(Path.ChangeExtension(file, ".snupkg"));
        if (Identity(package) != Identity(symbols) || symbols.Entries.Count(e => e.Name.EndsWith(".pdb", StringComparison.Ordinal)) != assemblies.Length)
            throw new InvalidDataException(file);

        foreach (var assembly in assemblies)
        {
            string name = Path.ChangeExtension(assembly.FullName, ".pdb");
            using var image = ReadEntry(assembly);
            using var reader = new PEReader(image);
            var record = reader.ReadDebugDirectory().Single(item => item.Type == DebugDirectoryEntryType.CodeView);
            var expected = new BlobContentId(reader.ReadCodeViewDebugDirectoryData(record).Guid, record.Stamp);
            using var pdb = ReadEntry(symbols.GetEntry(name) ?? throw new InvalidDataException(name));
            using var provider = MetadataReaderProvider.FromPortablePdbStream(pdb);
            if (expected != new BlobContentId(provider.GetMetadataReader().DebugMetadataHeader!.Id))
                throw new InvalidDataException($"{file} mismatched symbols for {name}");

            matched++;
        }

        pairs++;
    }

    if (pairs != Directory.GetFiles(folder, "*.snupkg").Length)
        throw new InvalidDataException($"Unexpected symbol packages in {folder}");

    Console.WriteLine($"PASS {Path.GetFileName(folder)} packages={archives.Length} symbolPackages={pairs} portablePdbMatches={matched}");
}

static (string Id, string Version) Identity(ZipArchive archive)
{
    using var stream = archive.Entries.Single(e => e.Name.EndsWith(".nuspec", StringComparison.Ordinal)).Open();
    var metadata = XDocument.Load(stream).Root!.Elements().Single(e => e.Name.LocalName == "metadata");

    return (metadata.Elements().Single(e => e.Name.LocalName == "id").Value,
        metadata.Elements().Single(e => e.Name.LocalName == "version").Value);
}

static MemoryStream ReadEntry(ZipArchiveEntry entry)
{
    using var stream = entry.Open();
    var content = new MemoryStream();
    stream.CopyTo(content);
    content.Position = 0;

    return content;
}
