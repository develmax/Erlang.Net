using System.Security.Cryptography;
using static Erlang.Tests.IntegerSpecNames;
using Guard = Erlang.Tests.ProcLibGuardNames;
using Budget = Erlang.Tests.EtsBudgetNames;
using Reverse = Erlang.Tests.EtsReverseNames;

namespace Erlang.Tests;

internal static class IntegerSpecChecks
{
    internal static Task Verify((string Profile, string Digest) sample)
        => VerifyGuest(
            Module,
            (Source, SourceDigest),
            (Image, ImageDigest),
            sample
        );

    internal static Task VerifyBudget((string Profile, string Digest) sample)
        => VerifyGuest(
            Budget.Module,
            (Budget.Source, Budget.SourceDigest),
            (Budget.Image, Budget.ImageDigest),
            sample
        );

    internal static Task VerifyReverse((string Profile, string Digest) sample)
        => VerifyGuest(
            Reverse.Module,
            (Reverse.Source, Reverse.SourceDigest),
            (Reverse.Image, Reverse.ImageDigest),
            sample,
            withLists: true
        );

    private static async Task VerifyGuest(
        string module,
        (string Suffix, string Digest) source,
        (string Suffix, string Digest) code,
        (string Profile, string Digest) sample,
        bool withLists = false
    )
    {
        _ = IntegerArithmeticChecks.Resource(source);
        var image = IntegerArithmeticChecks.Resource(code);
        string[] imports = withLists ? [Guard.ErlangModule, Ets, Reverse.Lists] : [Guard.ErlangModule, Ets];
        var libraries = imports.Select(name => withLists && name == Ets
            ? RuntimeModuleSelection.Managed(Ets, [Guard.ErlangModule, Reverse.Lists])
            : RuntimeModuleSelection.Managed(name)).ToList();
        libraries.Add(RuntimeModuleSelection.BeamWithRegistryImports(module, image, imports));
        var selected = new RuntimeLibrarySelection(libraries);
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selected, options, CancellationToken.None);
        var providers = runtime.LibrarySelection.Modules;
        if (providers.Count != libraries.Count || !providers.Any(item => item.Module == module)
            || imports.Any(name => !providers.Any(item => item.Module == name))
            || providers.Any(item => item.Module == module
            ? item.Backend != RuntimeModuleBackend.Beam || !StringComparer.OrdinalIgnoreCase.Equals(item.InputSha256, code.Digest)
            : item.Backend != RuntimeModuleBackend.Managed || item.InputSha256 is not null))
            throw new InvalidOperationException(IntegerWorkNames.Failure);

        await using var actor = new RuntimeNodeFoundationHostActor(runtime);

        async Task<string> Observe(ProcessContext context)
        {
            var result = await runtime.Modules.Call(
                context,
                module,
                ListSequenceNames.Run,
                Term.A(sample.Profile)
            );

            return Convert.ToHexString(SHA256.HashData(ExternalTermFormat.Encode(result)));
        }
        string observed = withLists
            ? await actor.InvokeWithDeadline500Async(Observe, Reverse.Deadline)
            : await actor.InvokeAsync(Observe);
        if (observed != sample.Digest)
            throw new InvalidOperationException($"{IntegerWorkNames.Failure} {module} {sample.Profile} {observed}");
    }
}
