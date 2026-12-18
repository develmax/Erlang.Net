using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Erlang.Compiler;

internal static class BeamOtpEtfCompression
{
    private const string Library = "Erlang.Beam.Zlib";
    private const int DocumentationLevel = 6;
    private const int CompressedHeaderSize = 6;
    private const int VersionSize = 1;
    private const byte CompressedTag = 80;
    private const int BufferError = -5;
    private const string Failed = "Pinned OTP zlib could not compress the BEAM documentation payload.";

    internal static bool HasPinnedCompressor => OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64;

    // external.c walks flat keys in physical atom-index order unless
    // term_to_binary explicitly requests deterministic encoding.
    internal static IReadOnlyList<KeyValuePair<Term, Term>> MapEntries(MapTerm map) =>
        map.FlatKeys426 is null ? map.Entries : map.FlatPairs();

    internal static byte[] Encode(Term document, bool debugInfo = false, bool deterministic = true)
    {
        var options = new EtfEncodingOptions
        {
            Deterministic = deterministic,
            MapEntries = MapEntries,
            MaximumNestingDepth = debugInfo ? EtfResourceLimits.CompilerDebugNestingDepth : EtfResourceLimits.MaximumNestingDepth
        };
        if (!HasPinnedCompressor)
        {
            return ExternalTermFormat.Encode(document, options with { CompressionLevel = DocumentationLevel });
        }

        byte[] plain = ExternalTermFormat.Encode(document, options);
        if (plain.Length <= CompressedHeaderSize)
        {
            return plain;
        }

        byte[] body = plain.AsSpan(VersionSize).ToArray();
        uint compressedSize = checked((uint)(plain.Length - CompressedHeaderSize));
        byte[] compressed = new byte[compressedSize];
        int status = Compress(
            body,
            (uint)body.Length,
            compressed,
            ref compressedSize
        );
        if (status == BufferError)
        {
            return plain;
        }
        if (status != 0 || compressedSize > compressed.Length)
        {
            throw new InvalidOperationException(Failed);
        }

        byte[] result = new byte[CompressedHeaderSize + compressedSize];
        result[0] = plain[0];
        result[1] = CompressedTag;
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(2), body.Length);
        compressed.AsSpan(0, (int)compressedSize).CopyTo(result.AsSpan(CompressedHeaderSize));

        return result;
    }

    // beam_asm uses the complete zlib stream for compressed_literals. ETF
    // compression above has a separate header and can choose the plain input.
    internal static byte[] CompressPayload(byte[] input)
    {
        if (!HasPinnedCompressor)
        {
            using var output = new MemoryStream();
            using (var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(input);
            }

            return output.ToArray();
        }

        // zlib compressBound for the default window and memory levels.
        uint size = (uint)input.Length;
        uint length = checked(size + (size >> 12) + (size >> 14) + (size >> 25) + 13);
        byte[] buffer = new byte[length];
        if (Compress(
            input,
            size,
            buffer,
            ref length
        ) != 0)
        {
            throw new InvalidOperationException(Failed);
        }

        return buffer.AsSpan(0, checked((int)length)).ToArray();
    }

    [DllImport(Library, EntryPoint = "erlang_beam_zlib_compress", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    private static extern int Compress(
        [In] byte[] source,
        uint sourceSize,
        [Out] byte[] destination,
        ref uint destinationSize
    );
}
