using System.Security.Cryptography;
using static Erlang.Tests.IntegerIdentityNames;
using static Erlang.Tests.ProcessPayloadCoreAccess;
using Collector = Erlang.Tests.InternalGarbageCollectionHostNames;
using Guard = Erlang.Tests.ProcLibGuardNames;

namespace Erlang.Tests;

internal static class IntegerIdentityChecks
{
    private static byte[] Resource(string suffix, string digest)
    {
        var assembly = typeof(IntegerIdentityChecks).Assembly;
        string path = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(path)!;
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        byte[] data = buffer.ToArray();
        if (Convert.ToHexString(SHA256.HashData(data)) != digest)
            throw new InvalidOperationException(Failure);

        return data;
    }

    private static Task<ProcessRuntime> Create()
    {
        _ = Resource(Source, SourceDigest);
        var image = Resource(Image, ImageDigest);
        string[] providers = [Guard.ErlangModule, Guard.ListsModule, Collector.Module];
        var selected = providers.Select(name => RuntimeModuleSelection.Managed(name)).ToList();
        selected.Add(RuntimeModuleSelection.BeamWithRegistryImports(Module, image, providers));
        var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };

        return ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(selected), options, CancellationToken.None);
    }

    private static Task<Term> Run(RuntimeNodeFoundationHostActor actor, string profile)
        => actor.InvokeAsync(async context => await context.Runtime.Modules.Call(
            context,
            Module,
            ListSequenceNames.Run,
            Term.A(profile)
        ));

    internal static async Task LiteralAndPrivate()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (var (name, digest) in Profiles)
        {
            var observed = await Run(actor, name);
            string actual = Convert.ToHexString(SHA256.HashData(ExternalTermFormat.Encode(observed)));
            if (actual != digest)
                throw new InvalidOperationException($"{Failure} {name} {actual} {observed}");
        }
    }

    internal static async Task Opaque()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        int calls = 0;
        // Replace the selected entries in this private runtime. The first
        // binary operation must see a detached copy, then stop at our marker.
        runtime.Modules.Apply(registry =>
        {
            registry.DeleteModule(Guard.ErlangModule);
            foreach (var operation in new[] { Plus, Minus, Times })
                registry.Register(
                    Guard.ErlangModule,
                    operation,
                    2,
                    (_, arguments) =>
                    {
                        if (arguments.Any(item => item is not Integer || Property(item, ListSequenceNames.OwnedInteger) is not null)
                            || !arguments.Cast<Integer>().Any(item => item.Value.GetBitLength() > ListSequenceNames.Magnitude))
                            throw new InvalidOperationException(Failure);
                        Interlocked.Increment(ref calls);
                        throw new ErlangException(Term.A(OverrideReason));
                    }
                );
        });
        try
        {
            _ = await Run(actor, Literal);
        }
        catch (ErlangException error) when (calls == 1 && error.Reason.Equals(Term.A(OverrideReason)))
        {
            return;
        }
        throw new InvalidOperationException(Failure);
    }
}
