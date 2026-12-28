using System.Security.Cryptography;
using Arithmetic = Erlang.Tests.IntegerArithmeticNames;
using DivPair = Erlang.Tests.IntegerDivisionPairNames;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Pair = Erlang.Tests.IntegerPairNames;
using Sequence = Erlang.Tests.BoxedSequenceNames;
using Uneven = Erlang.Tests.UnevenSequenceNames;

namespace Erlang.Tests;

internal static class IntegerArithmeticChecks
{
    internal static Task Operators()
        => Compare(
            Arithmetic.Module,
            (Arithmetic.Source, Arithmetic.SourceDigest),
            (Arithmetic.Image, Arithmetic.ImageDigest),
            Arithmetic.Profiles
        );

    internal static Task Ranges()
        => Compare(
            Sequence.Module,
            (Sequence.Source, Sequence.SourceDigest),
            (Sequence.Image, Sequence.ImageDigest),
            Sequence.Profiles
        );

    internal static Task Divisions()
        => Compare(
            DivPair.Module,
            (DivPair.Source, DivPair.SourceDigest),
            (DivPair.Image, DivPair.ImageDigest),
            DivPair.Profiles
        );

    internal static Task Pairs()
        => Compare(
            Pair.Module,
            (Pair.Source, Pair.SourceDigest),
            (Pair.Image, Pair.ImageDigest),
            Pair.Profiles
        );

    internal static Task UnevenRanges()
        => Compare(
            Uneven.Module,
            (Uneven.Source, Uneven.SourceDigest),
            (Uneven.Image, Uneven.ImageDigest),
            Uneven.Profiles
        );

    internal static byte[] Resource((string Suffix, string Digest) fixture)
    {
        var assembly = typeof(IntegerArithmeticChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(item => item.EndsWith(fixture.Suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(name)!;
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != fixture.Digest)
            throw new InvalidOperationException(Arithmetic.Failure);

        return bytes;
    }

    internal static Task<ProcessRuntime> Create(
        string module,
        (string Suffix, string Digest) source,
        (string Suffix, string Digest) image
    )
    {
        _ = Resource(source);
        byte[] code = Resource(image);
        string[] providers = [Guard.ErlangModule, Guard.ListsModule, Collector.Module];
        var selected = providers.Select(name => RuntimeModuleSelection.Managed(name)).ToList();
        selected.Add(RuntimeModuleSelection.BeamWithRegistryImports(module, code, providers));
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };

        return ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(selected), options, CancellationToken.None);
    }

    private static async Task Compare(
        string module,
        (string Suffix, string Digest) source,
        (string Suffix, string Digest) image,
        (string Name, string Digest)[] profiles
    )
    {
        await using var runtime = await Create(module, source, image);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        if (runtime.LibrarySelection.Modules.Any(item => item.Backend !=
            (item.Module == module ? RuntimeModuleBackend.Beam : RuntimeModuleBackend.Managed)))
            throw new InvalidOperationException(Arithmetic.Failure);
        foreach (var (profile, expected) in profiles)
        {
            Term observed = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                module,
                ListSequenceNames.Run,
                Term.A(profile)
            ));
            string actual = Convert.ToHexString(SHA256.HashData(ExternalTermFormat.Encode(observed)));
            if (actual != expected)
                throw new InvalidOperationException($"{Arithmetic.Failure} {module} {profile} {actual} {observed}");
        }
    }
}
