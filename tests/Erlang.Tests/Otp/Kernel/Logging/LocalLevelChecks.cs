using System.Security.Cryptography;
using static Erlang.Tests.LocalLevelNames;
using static Erlang.Tests.LocalLoggerNames;
using static Erlang.Tests.LocalLoggerTranscript;

namespace Erlang.Tests;

internal static class LocalLevelChecks
{
    private static byte[] Read(string suffix, string digest)
    {
        var assembly = typeof(LocalLevelChecks).Assembly;
        var key = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(key)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        var bytes = output.ToArray();
        Require(Convert.ToHexString(SHA256.HashData(bytes)) == digest);

        return bytes;
    }

    internal static Task Generated() => Replay(null);

    internal static Task Original() => Replay(Read(Image, ImageDigest));

    private static async Task Replay(byte[]? image)
    {
        var fixture = ExternalTermFormat.Decode(Read(LocalLevelNames.Fixture, FixtureDigest));
        string[] dependencies = [Runtime, LocalLoggerNames.Lists, Logger];
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Runtime),
            RuntimeModuleSelection.Managed(LocalLoggerNames.Lists),
            RuntimeModuleSelection.ManagedLocalLogger(),
            image is null
                ? RuntimeModuleSelection.Managed(Filters, dependencies)
                : RuntimeModuleSelection.Beam(Filters, image, dependencies)
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image is null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        if (image is null)
            vm.AssertManagedOnly();
        Require(vm.Modules.HasExport(Logger, Compare, 2));
        Require(!vm.Modules.HasExport(Logger, Server, 0));
        foreach (var module in vm.LibrarySelection.Modules)
        {
            bool linked = image is not null && module.Module == Filters;
            Require(module.RegistryImports.Count == 0);
            Require(module.Backend == (linked ? RuntimeModuleBackend.Beam : RuntimeModuleBackend.Managed));
            Require(linked
                ? string.Equals(module.InputSha256, ImageDigest, StringComparison.OrdinalIgnoreCase)
                : module.InputSha256 is null);
        }

        await OsContract.Exercise(
            vm,
            async caller =>
        {
            int calls = 0;
            int failures = 0;
            foreach (TupleTerm row in Cons.Items(fixture))
            {
                ++calls;
                Term result;
                try
                {
                    var value = await vm.Modules.Call(
                        caller,
                        ((Atom)row.Items[0]).Name,
                        ((Atom)row.Items[1]).Name,
                        row.Items[2],
                        row.Items[3]
                    );
                    result = Term.Tuple(Term.A(Ok), value);
                }
                catch (ErlangException error)
                {
                    ++failures;
                    result = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, error.StackTraceTerm);
                }

                if (!row.Items[4].Equals(result))
                    throw new InvalidDataException($"Level call {calls} expected {row.Items[4]}, received {result}");
            }
            Require(calls == Calls && failures == Failures);
        }
        );
    }
}
