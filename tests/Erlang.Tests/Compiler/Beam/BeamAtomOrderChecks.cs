using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Admission = Erlang.Tests.BeamAtomOrderNames;

namespace Erlang.Tests;

internal static class BeamAtomOrderChecks
{
    internal static Task Direct() => Compare(null);

    internal static Task ErlangBif() => Compare(Admission.Erlang);

    internal static Task InternalBif() => Compare(Admission.Internal);

    private static void Require(bool expected)
    {
        if (!expected)
            throw new InvalidOperationException(Admission.Failure);
    }

    private static byte[] Resource(string suffix, string digest)
    {
        var assembly = typeof(BeamAtomOrderChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(name)!;
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        byte[] bytes = buffer.ToArray();
        Require(Convert.ToHexString(SHA256.HashData(bytes)) == digest);

        return bytes;
    }

    private static Task<ProcessRuntime> Create(bool strict)
    {
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = strict,
            DirtyCpuSchedulerCount = 1,
            DirtyIoSchedulerCount = 1
        };
        var modules = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Admission.Erlang),
            RuntimeModuleSelection.Managed(Admission.Internal)
        ]);

        return ProcessRuntime.CreateWithOptionsAsync(modules, options, CancellationToken.None);
    }

    private static IEnumerable<(string Name, byte[] Image, int Count)> Rejected(byte[] valid)
    {
        List<BeamChunk> chunks = BeamStructureReader.ReadChunks(new BeamCursor(valid));

        ReadOnlySpan<byte> Payload(string id) => chunks.Single(chunk => chunk.Id == id).Payload.Span;

        byte[] Change(string id, byte[]? replacement = null) =>
            BeamfileChunkAccess.Form(chunks
                .Where(chunk => chunk.Id != id || replacement is not null)
                .Select(chunk => BeamfileChunkAccess.Chunk(
                    BinaryPrimitives.ReadUInt32BigEndian(valid.AsSpan(chunk.HeaderOffset)),
                    chunk.Id == id ? replacement! : chunk.Payload.ToArray()
                ))
                .ToArray());

        // Keep the declared counts. The last entry in each truncated chunk is incomplete.
        int cutoff = Payload(BeamWire.AtomsChunk).IndexOf(Encoding.UTF8.GetBytes(Admission.Markers[Admission.EarlyAtomCount]));
        Require(cutoff > 0);
        int word = BeamLiteralWire.EntrySizeFieldBytes;
        Require(BinaryPrimitives.ReadInt32BigEndian(Payload(BeamLiteralWire.Chunk)) == BeamLiteralWire.UncompressedTableMarker);
        int firstTermSize = BinaryPrimitives.ReadInt32BigEndian(Payload(BeamLiteralWire.Chunk)[(2 * word)..]);

        yield return (Admission.Wrong, valid, Admission.Markers.Length);
        yield return (Admission.Module, Change(BeamWire.CodeChunk), 0);
        yield return (Admission.Module, Change(BeamWire.AtomsChunk, Payload(BeamWire.AtomsChunk)[..cutoff].ToArray()), Admission.EarlyAtomCount);
        yield return (Admission.Module, Change(BeamWire.ImportsChunk), Admission.TableAtomCount);
        yield return (Admission.Module, Change(BeamWire.ExportsChunk), Admission.TableAtomCount);
        yield return (Admission.Module, Change(BeamLiteralWire.Chunk, Payload(BeamLiteralWire.Chunk)[..(3 * word + firstTermSize)].ToArray()), Admission.FirstLiteralCount);
        yield return (Admission.Module, Change(Admission.Line, Payload(Admission.Line)[..(word - 1)].ToArray()), Admission.Markers.Length);
    }

    private static IEnumerable<(byte[] Image, bool Accepted)> OptionalTables(byte[] valid)
    {
        var chunks = BeamStructureReader.ReadChunks(new BeamCursor(valid));
        Require(chunks.All(chunk => chunk.Id != BeamLambdaWire.Chunk));
        int word = BeamIffWire.IdentifierBytes;
        uint lambdaId = BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(BeamLambdaWire.Chunk));

        byte[] Chunk(BeamChunk chunk, bool truncateLocals = false)
        {
            var data = truncateLocals && chunk.Id == Admission.Locals
                ? chunk.Payload[..(word - 1)] : chunk.Payload;

            return BeamfileChunkAccess.Chunk(BinaryPrimitives.ReadUInt32BigEndian(valid.AsSpan(chunk.HeaderOffset)), data.ToArray());
        }

        byte[] WithLambda(params int[] fields)
        {
            byte[] table = new byte[fields.Length * word];
            for (int index = 0; index < fields.Length; index++)
                BinaryPrimitives.WriteInt32BigEndian(table.AsSpan(index * word), fields[index]);
            var lambda = BeamfileChunkAccess.Chunk(lambdaId, table);

            return BeamfileChunkAccess.Form(chunks.Select(chunk => Chunk(chunk)).Append(lambda).ToArray());
        }

        // Normal ERTS preparation ignores LocT. FunT is read before LitT.
        yield return (BeamfileChunkAccess.Form(chunks.Select(chunk => Chunk(chunk, true)).ToArray()), true);
        yield return (WithLambda(0), true);
        yield return (WithLambda(1), false);
        yield return (WithLambda(
            1,
            1,
            0,
            0,
            0,
            0,
            0
        ), false);
        yield return (WithLambda(
            1,
            Admission.InvalidAtomIndex,
            0,
            1,
            0,
            0,
            0
        ), false);
    }

    private static async ValueTask<bool> Prepare(
        ProcessRuntime runtime,
        ProcessContext context,
        string? provider,
        Atom module,
        byte[] image
    )
    {
        if (provider is null)
        {
            try
            {
                using var prepared = runtime.Modules.PrepareBeam(image);

                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        Term result = await runtime.Modules.Call(
            context,
            provider,
            Admission.Prepare,
            module,
            new BitString(image)
        );
        if (result is ReferenceTerm)
            return true;
        Require(result.Equals(Term.Tuple(Term.A(Admission.Error), Term.A(Admission.BadFile))));

        return false;
    }

    private static void Check(ProcessRuntime runtime, int anchor, int admitted)
    {
        Require(!runtime.Modules.IsModuleLoaded(Admission.Module));
        for (int index = 0; index < Admission.Markers.Length; index++)
        {
            string marker = Admission.Markers[index];
            // IndexOf registers unknown names. Always check for presence first.
            Require(AtomNameRegistry.Exists(marker) == (index < admitted));
            if (index < admitted)
                Require(AtomNameRegistry.IndexOf(marker) - anchor == index + 1);
        }
    }

    private static async Task Compare(string? provider)
    {
        _ = Resource(Admission.Source, Admission.SourceDigest);
        byte[] valid = Resource(Admission.Image, Admission.ImageDigest);
        await CheckCase(
            Admission.Module,
            valid,
            Admission.Markers.Length,
            true
        );
        foreach (var (name, image, count) in Rejected(valid))
            if (provider is not null || name == Admission.Module)
                await CheckCase(
                    name,
                    image,
                    count,
                    false
                );

        foreach (var (image, accepted) in OptionalTables(valid))
            await CheckCase(
                Admission.Module,
                image,
                accepted ? Admission.Markers.Length : Admission.TableAtomCount,
                accepted
            );

        async Task CheckCase(
            string name,
            byte[] image,
            int count,
            bool accepted
        )
        {
            await using var runtime = await Create(false);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                var requested = Term.A(name);
                var module = Term.A(Admission.Module);
                int anchor = AtomNameRegistry.IndexOf(module.Name);
                Check(runtime, anchor, 0);
                Require(await Prepare(
                    runtime,
                    context,
                    provider,
                    requested,
                    image
                ) == accepted);
                Check(runtime, anchor, count);
                Require(await Prepare(
                    runtime,
                    context,
                    provider,
                    module,
                    valid
                ));
                Check(runtime, anchor, Admission.Markers.Length);
                int registered = AtomNameRegistry.Count;
                Require(await Prepare(
                    runtime,
                    context,
                    provider,
                    module,
                    valid
                ));
                Require(AtomNameRegistry.Count == registered);
                Check(runtime, anchor, Admission.Markers.Length);

                return true;
            });
        }
    }

    internal static async Task Policy()
    {
        byte[] valid = Resource(Admission.Image, Admission.ImageDigest);
        await using var runtime = await Create(true);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var module = Term.A(Admission.Module);
            int anchor = AtomNameRegistry.IndexOf(module.Name);
            Check(runtime, anchor, 0);
            Require(BeamFile.ReadMetadata(valid).Module == module.Name);
            Check(runtime, anchor, 0);
            runtime.AssertManagedOnly();
            foreach (string? provider in new string?[] { null, Admission.Erlang, Admission.Internal })
            {
                try
                {
                    _ = await Prepare(
                        runtime,
                        context,
                        provider,
                        module,
                        valid
                    );
                    throw new InvalidOperationException(Admission.Failure);
                }
                catch (ManagedOnlyViolationException)
                {
                    Check(runtime, anchor, 0);
                }
            }

            return true;
        });
        Require(runtime.FirstManagedOnlyViolation is not null);
        try
        {
            runtime.AssertManagedOnly();
            throw new InvalidOperationException(Admission.Failure);
        }
        catch (InvalidOperationException audit) when (ReferenceEquals(audit.InnerException, runtime.FirstManagedOnlyViolation))
        {
            // A caught policy violation remains visible to the host.
        }
    }
}
