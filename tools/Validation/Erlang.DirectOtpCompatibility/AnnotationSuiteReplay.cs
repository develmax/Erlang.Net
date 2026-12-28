using Erlang;
using System.Security.Cryptography;
using System.Text.Json;
using static AnnotationCheckNames;
using static Erlang.Term;

internal static class AnnotationSuiteReplay
{
    internal static async Task<int> RunCases(string folder, string mode, string root)
    {
        var packet = ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(folder, Capture)));
        var row = new LinkedCheckModule((TupleTerm)Cons.Items(packet).Single(), Run);
        if (row.Base.Digest != AnnotationDigest || row.Cases.Length != Cases || row.Base.Exports.Length != Entries)
            throw new InvalidDataException(DirectCheckNames.Invalid);
        bool original = mode == DirectCheckNames.Original;
        RuntimeModuleSelection[] selection =
        [
            row.Select(original ? root : null),
            RuntimeModuleSelection.Managed(DirectCheckNames.ErlangModule),
            RuntimeModuleSelection.Managed(Lists),
            RuntimeModuleSelection.Managed(Dictionary),
            RuntimeModuleSelection.Managed(Internal),
            RuntimeModuleSelection.Managed(Maps),
            RuntimeModuleSelection.Managed(Proplists),
            RuntimeModuleSelection.Managed(Bits, [DirectCheckNames.ErlangModule]),
            RuntimeModuleSelection.Managed(Unicode, [Lists, UnicodeUtil]),
            RuntimeModuleSelection.Managed(UnicodeUtil)
        ];
        await using var runtime = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(selection));
        row.Base.Verify(runtime, original, row.Dependencies);
        foreach (var (name, digest, dependencies) in Images)
        {
            var path = Path.Combine(name == Suite ? folder : Path.Combine(root, Stdlib), name + Extension);
            byte[] bytes = File.ReadAllBytes(path);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != digest)
                throw new InvalidDataException(DirectCheckNames.ImagePath);
            var image = runtime.Modules.PrepareBeam(bytes, new BeamDependencySelection(dependencies));
            if (image.Name != name || runtime.Modules.PublishPreparedBeam(image).Status != BeamPublicationStatus.Published)
                throw new InvalidDataException(DirectCheckNames.WrongOwner + name);
        }

        var results = new List<DirectObservation>();
        foreach (string function in Functions)
        {
            // Each upstream case receives its own process and empty Config, matching capture.
            var expected = Tuple(A(DirectCheckNames.Value), A(LinkedCheckNames.Ok));
            var probe = new DirectProbe(
                Suite,
                function,
                [Nil.Value],
                expected
            );
            results.AddRange(await DirectObservation.Observe(runtime, [probe], false));
        }
        row.Base.Verify(runtime, original, row.Dependencies);

        var report = new
        {
            mode,
            runtime.ManagedOnly,
            images = Images.Select(image => new { image.Name, image.Digest, image.Dependencies }),
            owners = runtime.LibrarySelection.Modules.Select(item => new
            {
                item.Module,
                backend = item.Backend.ToString(),
                item.InputSha256,
                assemblies = item.ManagedAssemblies
            }),
            total = results.Count,
            passed = results.Count(result => result.Match),
            cases = results.Select(result => new { result.Probe.Function, result.Match, actual = result.Actual.ToString() })
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

        return report.passed == report.total ? 0 : 1;
    }
}
