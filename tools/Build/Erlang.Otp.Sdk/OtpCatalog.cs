using System.Security.Cryptography;
using System.Text.Json;
using Erlang;

internal static class OtpCatalog
{
    private static readonly Dictionary<string, string[]> Managed = new(StringComparer.Ordinal)
    {
        ["application"] = [],
        ["binary"] = [],
        ["code"] = ["code_server", "init", "erlang", "erl_prim_loader", "filename", "lists",
            "beam_lib", "file", "io", "io_lib", "unicode", "zlib", "error_logger", "erl_features",
            "binary", "ets", "gb_sets", "gb_trees", "os", "erts_internal", "logger"],
        ["dets"] = ["dets_server", "dets_sup", "proc_lib", "ets", "sys", "qlc", "file", "io",
            "io_lib", "logger", "lists", "erlang"],
        ["erl_comment_scan"] = ["string"],
        ["erlang"] = [],
        ["erpc"] = [],
        ["error_logger"] = [],
        ["erts_internal"] = [],
        ["ets"] = [],
        ["file"] = [],
        ["gen_event"] = [],
        ["gen_server"] = [],
        ["gen_statem"] = [],
        ["io"] = ["io_lib", "erl_scan", "erl_parse", "unicode", "net_kernel"],
        ["lists"] = [],
        ["logger"] = [],
        ["maps"] = [],
        ["math"] = [],
        ["ordsets"] = [],
        ["proplists"] = [],
        ["queue"] = [],
        ["rpc"] = [],
        ["string"] = ["lists", "unicode", "unicode_util"],
        ["supervisor"] = [],
        ["sys"] = [],
        ["timer"] = [],
        ["unicode"] = ["lists", "unicode_util"],
        ["unicode_util"] = []
    };

    internal static void Index(string root, string output, IReadOnlyDictionary<string, string>? oracle = null)
    {
        var modules = new SortedDictionary<string, OtpModule>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src/Otp/Original"), "catalog.json", SearchOption.AllDirectories))
        {
            var directory = new DirectoryInfo(Path.GetDirectoryName(file)!);
            string app = directory.Name.Split('.')[2];
            using var catalog = JsonDocument.Parse(File.ReadAllText(file));
            var data = catalog.RootElement;
            var images = data.ValueKind == JsonValueKind.Array
                ? data.EnumerateArray().ToDictionary(e => e.GetProperty("Name").GetString()!, e => e.GetProperty("Sha256").GetString())
                : data.GetProperty("Images").EnumerateObject().ToDictionary(e => e.Name, e => e.Value.GetString());
            var approved = data.ValueKind == JsonValueKind.Array
                ? data.EnumerateArray().Where(e => !e.GetProperty("RequiresExplicitDependencies").GetBoolean())
                    .ToDictionary(e => e.GetProperty("Name").GetString()!, e => e.GetProperty("Dependencies").Deserialize<string[]>()!)
                : [];
            foreach (string path in Directory.EnumerateFiles(Path.Combine(directory.FullName, "Otp"), "*.beam", SearchOption.AllDirectories))
            {
                byte[] bytes = File.ReadAllBytes(path);
                string name = Path.GetFileNameWithoutExtension(path);
                var beam = BeamFile.ReadMetadata(bytes);
                if (beam.Module != name || Convert.ToHexString(SHA256.HashData(bytes)) != images[name])
                    throw new InvalidDataException(path);
                if (oracle != null && !bytes.AsSpan().SequenceEqual(File.ReadAllBytes(oracle[name])))
                    throw new InvalidDataException(oracle[name]);
                images.Remove(name);
                var imports = approved.GetValueOrDefault(name) ?? beam.Imports.Select(i => i.Module)
                    .Where(m => m != name && m is not ("erlang" or "erts_internal"))
                    .Distinct().Order(StringComparer.Ordinal).ToArray();
                modules.Add(name, new(app, imports, Managed.GetValueOrDefault(name)));
            }
            if (images.Count != 0)
                throw new InvalidDataException(file);
        }
        foreach (string name in Managed.Keys)
            _ = modules[name];
        File.WriteAllText(output, JsonSerializer.Serialize(modules));
    }
}
