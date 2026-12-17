using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal static class BeamContainerWriter
{
    private const int ChunkAlignment = 4;

    private const int ClosureRecordBytes = 6 * sizeof(int);
    private const int ClosureUniqueFieldOffset = 5 * sizeof(int);

    internal static byte[] WritePassModule(byte[] image, bool maybeEnabled, BeamModuleMetadata metadata)
    {
        var payloads = BeamStructureReader.ReadChunks(new BeamCursor(image)).ToDictionary(chunk => chunk.Id, chunk => chunk.Payload.ToArray(), StringComparer.Ordinal);
        if (metadata.TransformedDebugOptions is { } options)
        {
            if (!payloads.TryGetValue("Dbgi", out byte[]? debugInfo))
            {
                throw new NotSupportedException(BeamSourcePassDiagnostics.MissingTransformedDebugInfo);
            }

            metadata = BeamReleaseMetadataWriter.WithTransformedDebugInfo(metadata, debugInfo, options);
        }

        string[] essentialNames = [BeamWire.AtomsChunk, BeamWire.CodeChunk, "StrT", BeamWire.ImportsChunk, BeamWire.ExportsChunk, ClosureChunk, LiteralsChunk];
        var essentials = essentialNames.Where(payloads.ContainsKey).Select(name => (name, payloads[name])).ToList();
        if (maybeEnabled)
        {
            essentials.Add(MaybeFeatureMetadata());
        }

        return WriteModule(
            essentials.ToArray(),
            payloads["LocT"],
            payloads["Line"],
            payloads["Type"],
            metadata
        );
    }

    internal static (string Id, byte[] Payload) MaybeFeatureMetadata() =>
        ("Meta", ExternalTermFormat.Encode(Cons.From([
            Term.Tuple(Term.A("enabled_features"), Cons.From([Term.A(BeamMacroPreprocessor.MaybeFeature)]))
        ])));

    internal static byte[] WriteModule(
        (string Id, byte[] Payload)[] essentialChunks,
        byte[] locals,
        byte[] lines,
        byte[] types,
        BeamModuleMetadata metadata
    )
    {
        var essentials = essentialChunks.ToArray();
        int closures = Array.FindIndex(essentials, chunk => chunk.Id == ClosureChunk);
        byte[]? closurePayload = closures < 0 ? null : essentials[closures].Payload.ToArray();
        if (closurePayload is not null)
        {
            SetClosureUnique(closurePayload, 0);
            essentials[closures] = (ClosureChunk, closurePayload);
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        foreach (var (_, payload) in essentials)
        {
            hash.AppendData(payload);
        }

        byte[] digest = hash.GetHashAndReset();
        if (closurePayload is not null)
        {
            uint oldUnique = BinaryPrimitives.ReadUInt32BigEndian(digest)
                >> (FunctionCodeLayout.UniquePrefixBits - FunctionCodeLayout.OldUniqueBits);
            SetClosureUnique(closurePayload, oldUnique);
        }

        Term declared = Cons.From(metadata.Attributes.Select(attribute =>
            Term.Tuple(Term.A(attribute.Name), ModuleCodeAttributes.Values(attribute.Value))));
        byte[] attributes = ExternalTermFormat.Encode(ModuleCodeAttributes.WithDefaultVersion(declared, new BitString(digest)));
        byte[] info = metadata.CompileInfo ?? ExternalTermFormat.Encode(Cons.From([Term.Tuple(Term.A("version"), Term.String(CompilerVersion))]));
        byte[] debug = metadata.DebugInfo ?? ExternalTermFormat.Encode(Term.Tuple(
            Term.A("debug_info_v1"),
            Term.A("erl_abstract_code"),
            Term.Tuple(Term.A("none"), Cons.From([Term.A("deterministic")]))
        ));

        return Write([
            .. essentials,
            ("LocT", locals),
            ("Attr", attributes),
            ("CInf", info),
            ("Dbgi", debug),
            .. (metadata.Documentation is null ? Array.Empty<(string, byte[])>() : new[] { ("Docs", metadata.Documentation) }),
            ("Line", lines),
            ("Type", types)
        ]);
    }

    private static void SetClosureUnique(Span<byte> payload, uint unique)
    {
        for (int offset = sizeof(int) + ClosureUniqueFieldOffset; offset + sizeof(int) <= payload.Length; offset += ClosureRecordBytes)
        {
            BinaryPrimitives.WriteUInt32BigEndian(payload.Slice(offset, sizeof(int)), unique);
        }
    }

    internal static byte[] Write(IEnumerable<(string Id, byte[] Payload)> chunks)
    {
        using var body = new MemoryStream();
        body.Write("BEAM"u8);
        foreach (var (id, payload) in chunks)
        {
            body.Write(Encoding.ASCII.GetBytes(id));
            Word(body, payload.Length);
            body.Write(payload);
            int remainder = payload.Length % ChunkAlignment;
            if (remainder != 0)
            {
                body.Write(new byte[ChunkAlignment - remainder]);
            }
        }

        using var result = new MemoryStream();
        result.Write("FOR1"u8);
        Word(result, checked((int)body.Length));
        body.WriteTo(result);

        return result.ToArray();
    }

    internal static void Word(Stream output, int value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        output.Write(bytes);
    }
}
