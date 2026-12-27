using Erlang;
using System.Text;
using System.Text.Json;
using static DirectCheckNames;
using static KeyCheckNames;

internal static class KeyReplay
{
    internal static async Task<int> Run(string[] args)
    {
        bool original = args[2] == Original;
        var (api, total, errors) = args[0] switch
        {
            KeyCheckNames.Prefix => (PrefixApi, PrefixTotal, PrefixErrors),
            KeyCheckNames.Tails => (TailsApi, TailsTotal, TailsErrors),
            KeyCheckNames.Run => (Api, Total, Errors),
            _ => throw new InvalidDataException(Invalid)
        };
        bool callbacks = args[0] == KeyCheckNames.Tails;
        var selected = original
            ? RuntimeModuleSelection.Beam(Lists, File.ReadAllBytes(Path.Combine(args[3], ListsImage)))
            : RuntimeModuleSelection.Managed(Lists);
        List<RuntimeModuleSelection> modules = [selected];
        if (original || callbacks)
            modules.Add(RuntimeModuleSelection.Managed(ErlangModule));
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(modules),
            new RuntimeLibraryStartupOptions { ManagedOnly = !original },
            CancellationToken.None
        );
        var owner = runtime.LibrarySelection.Modules.Single(module => module.Module == Lists);
        if (original ? owner.Backend != RuntimeModuleBackend.Beam || owner.InputSha256 != ListsDigest
            : owner.Backend != RuntimeModuleBackend.Managed || owner.ManagedAssemblies.Count == 0)
            throw new InvalidDataException(WrongOwner + Lists);
        foreach (var (name, arity) in api)
        {
            if (!runtime.Modules.HasExport(Lists, name, arity)
                || (runtime.Modules.SourceOwner(Lists, name, arity) is PreparedBeamImage) != original)
                throw new InvalidDataException(WrongOwner + name);
        }

        var capture = callbacks
            ? TraversalCapture.Read(args[1], library: true)
            : ExternalTermFormat.Decode(File.ReadAllBytes(args[1]));
        if (capture is not TupleTerm { Items: [BitString digest, var rows] }
            || Encoding.ASCII.GetString(digest.ToArray()) != ListsDigest)
            throw new InvalidDataException(Invalid);
        var cases = Cons.Items(rows).Cast<TupleTerm>().Select(row => DirectProbe.From(row, Lists)).ToArray();
        if (cases.Length != total || cases.Count(test => test.Exception) != errors
            || !api.ToHashSet().SetEquals(cases.Select(test => (test.Function, test.Arguments.Length))))
            throw new InvalidDataException(Invalid);
        var observed = await DirectObservation.Observe(runtime, cases, false);
        if (!original)
            runtime.AssertManagedOnly();
        var groups = observed.GroupBy(row => row.Probe.Function).OrderBy(group => group.Key, StringComparer.Ordinal);
        var entries = groups.Select(group => new
        {
            function = group.Key,
            total = group.Count(),
            passed = group.Count(item => item.Match),
            results = group.Count(item => item.SameResult),
            exceptions = group.Count(item => item.Probe.Exception),
            traces = group.Count(item => item.SameTrace)
        });
        var failed = groups.SelectMany(group => group.Where(item => !item.Match).Take(2))
            .Select(item => new
            {
                item.Probe.Function,
                args = Cons.From(item.Probe.Arguments).ToString(),
                expected = item.Probe.Expected.ToString(),
                actual = item.Actual.ToString()
            });
        var report = new
        {
            mode = args[2],
            runtime.ManagedOnly,
            backend = owner.Backend.ToString(),
            owner.InputSha256,
            owner.ManagedAssemblies,
            total = observed.Length,
            passed = observed.Count(item => item.Match),
            results = observed.Count(item => item.SameResult),
            exceptions = observed.Count(item => item.Probe.Exception),
            traces = observed.Count(item => item.SameTrace),
            entries,
            failures = failed
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

        return report.passed == total ? 0 : 1;
    }
}
