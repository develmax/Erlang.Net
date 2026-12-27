using Erlang;

internal sealed record BeamProbe(
    bool Prepared,
    bool? HasOnLoad,
    string[] Captured,
    string[] Unbound
)
{
    public static async Task<Dictionary<string, BeamProbe>> Capture(Dictionary<string, string> paths)
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeNativePrimitiveProviders.RegisterCatalog(runtime, registry));
        var dependencies = new BeamDependencySelection(paths.Keys);
        var probes = new Dictionary<string, BeamProbe>(StringComparer.Ordinal);
        foreach (var (name, path) in paths.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            try
            {
                await using PreparedBeamImage image = runtime.Modules.PrepareBeam(File.ReadAllBytes(path), dependencies);
                if (image.Name != name || image.IsConsumed)
                    throw new InvalidDataException(InventoryDiagnostics.Image(name));
                probes.Add(
                    name,
                    new(
                        true,
                        image.HasOnLoad,
                        image.NativePrimitiveExports.Select(f => $"{f.Name}/{f.Arity}").Order(StringComparer.Ordinal).ToArray(),
                        []
                    )
                );
            }
            catch (NotSupportedException e) when (e.Data[InventoryDiagnostics.MissingPrimitive] is IEnumerable<(string, string, int)> missing)
            {
                var signatures = missing.Select(entry => $"{entry.Item1}:{entry.Item2}/{entry.Item3}").Order(StringComparer.Ordinal).ToArray();
                probes.Add(name, new(
                    false,
                    null,
                    [],
                    signatures
                ));
            }
        }

        return probes;
    }
}
