using System.Security.Cryptography;
using System.Text.Json;
using static Erlang.Analysis.AnalysisModule;

namespace Erlang.Analysis;

/// <summary>Portable Erlang.Net type summaries. This is not the OTP PLT binary format.</summary>
public sealed class PersistentLookupTable
{
    public const int CurrentFormat = 3;
    public const string CurrentEngine = "3.0";
    public const string CurrentOtp = "29.2.1";
    public const string FileName = "analysis.v3.json";
    private const int MaxBytes = 32 * 1024 * 1024;
    private const int MaxArity = 255;
    private const int MaxDepth = 32;

    public sealed record Entry(
        string Name,
        int Arity,
        TypeSignature[] Inferred,
        TypeSignature[] Contracts
    );
    public sealed record Alias(string Name, string[] Parameters, Shape Body);

    public sealed record Summary(string Name, Entry[] Functions)
    {
        public Dictionary<string, Shape> Aliases { get; init; } = [];
        public Alias[] Templates { get; init; } = [];
        public Entry[] Callbacks { get; init; } = [];
        public string? Input { get; init; }
        public string[] Dependencies { get; init; } = [];

        public string Digest() => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(this)));
    }

    public int Format { get; init; } = CurrentFormat;
    public string Engine { get; init; } = CurrentEngine;
    public string Otp { get; init; } = CurrentOtp;
    public Summary[] Modules { get; init; } = [];
    public Dictionary<string, string> External { get; init; } = [];
    public string? Snapshot { get; init; }
    public string? InterfaceHash { get; init; }

    public static PersistentLookupTable Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new InvalidDataException("Analysis table too large.");
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nameof(Format), out _) ||
            !root.TryGetProperty(nameof(Engine), out _) || !root.TryGetProperty(nameof(Otp), out _) ||
            !root.TryGetProperty(nameof(Modules), out _))
            throw new InvalidDataException("Missing analysis table version or module index.");
        if (root.GetProperty(nameof(Format)).ValueKind != JsonValueKind.Number ||
            !root.GetProperty(nameof(Format)).TryGetInt32(out int format) || format is not (1 or 2 or CurrentFormat) ||
            root.GetProperty(nameof(Engine)).ValueKind != JsonValueKind.String ||
            root.GetProperty(nameof(Engine)).GetString() != ($"{format}.0") ||
            root.GetProperty(nameof(Otp)).ValueKind != JsonValueKind.String ||
            root.GetProperty(nameof(Otp)).GetString() != CurrentOtp)
            throw new InvalidDataException("Incompatible analysis table version.");
        var table = root.Deserialize<PersistentLookupTable>()!;
        // Only import legacy public shapes. Local caches were produced by a
        // different solver and cannot be reused even for matching input hashes.
        if (format != CurrentFormat)
        {
            if (table.Modules == null || table.Modules.Any(m => m == null || m.Input != null))
                throw new InvalidDataException("Rebuild legacy analysis cache.");
            table = new() { Modules = table.Modules };
        }
        table.Validate();

        return table;
    }

    private static bool Valid(Shape? shape, int depth = 0) =>
        shape != null && depth <= MaxDepth && shape.Parts != null &&
        shape.Kind is "term" or "none" or "tuple" or "integer" or "float" or "number" or "boolean" or
            "param" or "invoke" or "item" or "numeric" or "sequence" or
            "atom" or "list" or "map" or "optional" or "field" or "binary" or "fun" or "reference" or "port" or "pid" or "union" &&
        shape.Parts.All(x => Valid(x, depth + 1));

    private void Validate()
    {
        if (Format != CurrentFormat || Engine != CurrentEngine || Otp != CurrentOtp)
            throw new InvalidDataException($"Incompatible analysis table (format {Format}, engine {Engine}, OTP {Otp}).");
        if (Modules == null || External == null) throw new InvalidDataException("Invalid module index.");
        var names = new HashSet<string>();
        foreach (var module in Modules)
        {
            if (module == null || string.IsNullOrEmpty(module.Name) || !names.Add(module.Name) ||
                module.Functions == null || module.Dependencies == null || module.Dependencies.Any(string.IsNullOrEmpty))
                throw new InvalidDataException("Invalid or duplicate analysis module.");
            if (module.Templates == null || module.Templates.Any(t => t == null || string.IsNullOrEmpty(t.Name) ||
                t.Parameters == null || t.Parameters.Length > MaxArity || t.Parameters.Any(string.IsNullOrEmpty) ||
                t.Parameters.Distinct().Count() != t.Parameters.Length || !Valid(t.Body)))
                throw new InvalidDataException("Invalid parameterized type alias.");
            if (module.Aliases == null || module.Aliases.Values.Any(x => !Valid(x)) || module.Callbacks == null)
                throw new InvalidDataException("Invalid public type information.");
            foreach (var group in new[] { module.Functions, module.Callbacks })
                ValidateEntries(group);
        }
    }

    private static void ValidateEntries(Entry[] entries)
    {
        var keys = new HashSet<(string, int)>();
        foreach (var entry in entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Name) || entry.Arity is < 0 or > MaxArity ||
                !keys.Add((entry.Name, entry.Arity)) || entry.Inferred == null || entry.Contracts == null ||
                entry.Inferred.Concat(entry.Contracts).Any(t => t?.Arguments == null ||
                    t.Arguments.Length != entry.Arity || t.Identity < -1 || t.Identity >= entry.Arity ||
                    t.Relations == null || t.Relations.Any(r => r == null || r.Left < 0 || r.Right < 0 ||
                        r.Left >= entry.Arity || r.Right >= entry.Arity || r.Operator is not ("=:=" or "=/=" or "<" or ">" or "=<" or ">=")) ||
                    !Valid(t.Result) || t.Arguments.Any(x => !Valid(x))))
                throw new InvalidDataException("Invalid or duplicate analysis entry.");
        }
    }

    public void Write(string path)
    {
        Validate();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Analysis table too large.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    internal Dictionary<string, string> Digests() => Modules.ToDictionary(m => m.Name, m => m.Digest());

    // Reuse only closed sets of modules whose inputs and providers survived.
    // Invalidation travels through reverse edges, including cycles and removals.
    public IReadOnlySet<string> Reusable(IReadOnlyDictionary<string, string> current, PersistentLookupTable references)
    {
        Validate();
        references.Validate();
        var providers = references.Digests();
        var dirty = new HashSet<string>(External.Keys.Concat(providers.Keys)
            .Where(k => External.GetValueOrDefault(k) != providers.GetValueOrDefault(k)));
        var reverse = new Dictionary<string, List<string>>();
        var retained = new HashSet<string>();
        foreach (var item in Modules)
        {
            if (item.Input == null || current.GetValueOrDefault(item.Name) != item.Input) dirty.Add(item.Name);
            else retained.Add(item.Name);
            foreach (var dep in item.Dependencies)
            {
                if (!reverse.TryGetValue(dep, out var dependents)) reverse[dep] = dependents = [];
                dependents.Add(item.Name);
            }
        }
        dirty.UnionWith(current.Keys.Except(retained));
        var pending = new Queue<string>(dirty);
        while (pending.TryDequeue(out var changed))
        {
            retained.Remove(changed);
            if (reverse.TryGetValue(changed, out var dependents))
                foreach (string dependent in dependents)
                    if (dirty.Add(dependent)) pending.Enqueue(dependent);
        }

        return retained;
    }
}
