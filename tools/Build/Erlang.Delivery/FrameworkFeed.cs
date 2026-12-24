using System.IO.Compression;
using System.Xml.Linq;

internal static class FrameworkFeed
{
    // Each SDK packs its own compiler, Roslyn and symbols. Keep the .NET 10
    // package metadata and add the matching .NET 11 framework groups before signing.
    internal static void Combine(string feed, string second)
    {
        var files = Directory.GetFiles(feed, "*.nupkg").Concat(Directory.GetFiles(feed, "*.snupkg")).ToArray();
        if (!files.Select(Path.GetFileName).ToHashSet().SetEquals(Directory.GetFiles(second).Select(Path.GetFileName)))
            throw new InvalidDataException("Different package sets for .NET 10 and .NET 11");
        foreach (var file in files)
        {
            using var source = ZipFile.OpenRead(Path.Combine(second, Path.GetFileName(file)));
            using var target = ZipFile.Open(file, ZipArchiveMode.Update);
            var original = ReadSpec(target);
            var added = ReadSpec(source);
            if (Identity(original) != Identity(added))
                throw new InvalidDataException(file);
            foreach (var item in source.Entries.Where(x => x.FullName.Split('/').Contains("net11.0")))
            {
                if (target.GetEntry(item.FullName) != null)
                    throw new InvalidDataException(item.FullName);
                using var input = item.Open();
                using var output = target.CreateEntry(item.FullName).Open();
                input.CopyTo(output);
            }
            foreach (var group in added.Descendants().Where(x => x.Name.LocalName == "group" && (string?)x.Attribute("targetFramework") == "net11.0"))
            {
                var parent = original.Descendants(group.Parent!.Name).Single();
                parent.Add(new XElement(group));
            }
            var spec = Spec(target);
            using var stream = spec.Open();
            stream.SetLength(0);
            original.Save(stream);
        }
    }

    private static ZipArchiveEntry Spec(ZipArchive zip) => zip.Entries.Single(x => x.FullName.EndsWith(".nuspec"));

    private static XElement ReadSpec(ZipArchive zip)
    {
        using var stream = Spec(zip).Open();

        return XElement.Load(stream);
    }

    private static (string, string) Identity(XElement root)
    {
        var meta = root.Elements().Single(x => x.Name.LocalName == "metadata");

        string Field(string name) => meta.Elements().Single(x => x.Name.LocalName == name).Value;

        return (Field("id"), Field("version"));
    }

    internal static void Verify(ZipArchive zip, string name)
    {
        var paths = zip.Entries.Select(x => x.FullName).ToHashSet(StringComparer.Ordinal);
        foreach (var path in paths.Where(x => x.Contains("/net10.0/") && (x.EndsWith(".dll") || x.EndsWith(".pdb") || x.EndsWith(".runtimeconfig.json") || x.EndsWith("/_._"))))
        {
            if (!paths.Contains(path.Replace("/net10.0/", "/net11.0/")))
                throw new InvalidDataException($"Missing .NET 11 counterpart for {name}: {path}");
        }
    }
}
