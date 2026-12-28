using Erlang;
using System.Security.Cryptography;
using System.Text.Json;
using static DirectCheckNames;
using N = FreadCheckNames;

internal static class FreadReplay
{
    internal static async Task<int> Run(string[] args)
    {
        var module = Read(args[1]);
        bool original = args[2] == Original;
        var request = original
            ? module.OriginalImage(args[3], module.Dependencies)
            : RuntimeModuleSelection.Managed(module.Name, module.Dependencies);
        var selection = new RuntimeLibrarySelection(
        [
            request,
            .. module.Dependencies.Select(entry => RuntimeModuleSelection.Managed(entry))
        ]);
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            selection,
            new RuntimeLibraryStartupOptions { ManagedOnly = !original },
            CancellationToken.None
        );
        module.Verify(runtime, original, module.Dependencies);
        var rows = new List<DirectObservation>();
        foreach (var batch in module.Cases.Chunk(BatchSize))
            rows.AddRange(await DirectObservation.Observe(runtime, batch, false));
        if (!rows.Select(entry => entry.Probe).SequenceEqual(module.Cases))
            throw new InvalidDataException(Invalid);
        module.Verify(runtime, original, module.Dependencies);
        if (!original)
            runtime.AssertManagedOnly();

        var differences = rows.Select((row, index) => (row, index)).Where(pair => !pair.row.Match).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            backend = args[2],
            digest = N.Digest,
            runtime.ManagedOnly,
            observations = rows.Count,
            results = rows.Count(entry => entry.SameResult),
            traces = rows.Count(entry => entry.SameTrace),
            equal = rows.Count - differences.Length,
            mismatches = differences.Take(MaxDifferences).Select(pair => new
            {
                pair.index,
                arguments = Text(Cons.From(pair.row.Probe.Arguments)),
                expected = Text(pair.row.Probe.Expected),
                actual = Text(pair.row.Actual)
            }),
            owners = runtime.LibrarySelection.Modules.Select(entry => new
            {
                entry.Module,
                backend = entry.Backend.ToString(),
                entry.InputSha256,
                entry.ManagedAssemblies
            })
        }));

        return differences.Length == 0 ? 0 : 1;
    }

    private static DirectCheckModule Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != N.Digest)
            throw new InvalidDataException(Invalid);
        var module = new DirectCheckModule(Cons.Items(ExternalTermFormat.Decode(bytes)).Cast<TupleTerm>().Single());
        if (module.Name != N.Module || module.Digest != N.Image || module.Dependencies is not [ErlangModule, Lists]
            || module.Exports is not [(N.Function, 2), (N.Function, 3)]
            || module.Cases.Length != N.Calls || module.Cases.Count(row => row.Exception) != N.Exceptions
            || module.Cases.Count(row => row.Arguments.Length == 2) != N.SingleInput)
            throw new InvalidDataException(Invalid);

        return module;
    }

    private static string Text(Term value)
    {
        var text = value.ToString()!;

        return text.Length > MaxTextLength ? text[..MaxTextLength] : text;
    }
}
