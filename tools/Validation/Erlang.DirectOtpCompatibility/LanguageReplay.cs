using Erlang;
using System.Text.Json;
using static DirectCheckNames;
using N = LanguageCheckNames;

internal static class LanguageReplay
{
    private static Task<ProcessRuntime> Start(RuntimeLibrarySelection selection, bool strict)
        => ProcessRuntime.CreateWithOptionsAsync(
            selection,
            new RuntimeLibraryStartupOptions { ManagedOnly = strict },
            CancellationToken.None
        );

    private static async Task CheckVocabulary(LanguageCapture fixture)
    {
        await using var runtime = await Start(LanguageSelection.Strict(vocabulary: true), true);
        var module = runtime.LibrarySelection.Modules.Single(item => item.Module == N.Scan);
        var api = module.Exports.Where(row => row.Name != Metadata).Select(row => (row.Name, row.Arity)).ToHashSet();
        if (!api.SetEquals([(N.Reserved, 1), (N.FixedReserved, 1)]))
            throw new InvalidDataException(WrongOwner + N.Scan);
        var entries = fixture.Probes.Where(row => row.Module == N.Scan && row.Function is N.Reserved or N.FixedReserved).ToArray();
        var results = await LanguageObservation.Observe(runtime, entries);
        if (results.Length != entries.Length || results.Any(row => !row.Match))
            throw new InvalidDataException(Mismatch + N.Scan);
        runtime.AssertManagedOnly();
    }

    internal static async Task<int> Run(string[] args)
    {
        var fixture = LanguageCapture.Read(args[1]);
        var images = new Dictionary<string, string>(StringComparer.Ordinal);
        bool original = args[2] == Original;
        int rejections = original ? 0 : LanguageSelection.Rejections();
        var request = original ? LanguageSelection.Linked(args[3], images) : LanguageSelection.Strict();
        await using var runtime = await Start(request, !original);
        fixture.Verify(runtime, images);
        var observations = new List<DirectObservation>();
        foreach (var batch in fixture.Probes.Chunk(BatchSize))
            observations.AddRange(await LanguageObservation.Observe(runtime, batch));
        if (!observations.Select(item => item.Probe).SequenceEqual(fixture.Probes))
            throw new InvalidDataException(Invalid);
        fixture.Verify(runtime, images);
        var differences = observations.Select((row, index) => (row, index)).Where(pair => !pair.row.Match).ToArray();
        var workload = differences.Length == 0 ? await LanguageWorkload.Exercise(runtime, fixture) : null;
        fixture.Verify(runtime, images);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            backend = args[2],
            fixture.Profile,
            fixture.Digest,
            runtime.ManagedOnly,
            workload,
            rejections,
            observations = observations.Count,
            results = observations.Count(row => row.SameResult),
            exceptions = observations.Count(row => row.Probe.Exception),
            traces = observations.Count(row => row.SameTrace),
            equal = observations.Count - differences.Length,
            entries = observations.GroupBy(row => row.Probe.Key).Select(group => new
            {
                module = group.Key.Item1,
                function = group.Key.Item2,
                arity = group.Key.Item3,
                observations = group.Count(),
                results = group.Count(row => row.SameResult),
                exceptions = group.Count(row => row.Probe.Exception),
                traces = group.Count(row => row.SameTrace),
                equal = group.Count(row => row.Match)
            }),
            mismatches = differences.Select(pair => new
            {
                pair.index,
                pair.row.Probe.Module,
                pair.row.Probe.Function,
                pair.row.SameResult,
                pair.row.SameTrace,
                arguments = Cons.From(pair.row.Probe.Arguments).ToString(),
                expected = pair.row.Probe.Expected.ToString(),
                actual = pair.row.Actual.ToString()
            }),
            owners = runtime.LibrarySelection.Modules.Select(entry => new
            {
                entry.Module,
                backend = entry.Backend.ToString(),
                entry.InputSha256,
                entry.ManagedAssemblies,
                entry.RegistryImports
            })
        }));
        if (!original)
            await CheckVocabulary(fixture);

        return differences.Length == 0 ? 0 : 1;
    }
}
