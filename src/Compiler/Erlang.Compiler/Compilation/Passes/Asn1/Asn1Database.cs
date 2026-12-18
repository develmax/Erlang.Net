using System.Buffers.Binary;
using System.Security.Cryptography;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler.Passes;

// ets:tab2file/2 writes a closed internal disk_log. ASN.1 uses anonymous,
// protected sets with the first tuple element as the key.
internal static class Asn1Database
{
    private const int SizeWidth = sizeof(int);
    private const int MaxChunkSize = 65536;
    private const int RecordHeaderSize = SizeWidth + sizeof(int);
    private const int LargeRecord = MaxChunkSize - RecordHeaderSize;
    private const int MajorVersion = 1;
    private const int KeyPosition = 1;
    // ets:file2tab reads the header alone, then requests 100 terms per chunk.
    private const int ObjectsPerChunk = 100;
    private static ReadOnlySpan<byte> Closed => [1, 2, 3, 4, 99, 88, 77, 11];
    private static ReadOnlySpan<byte> Opened => [1, 2, 3, 4, 6, 7, 8, 9];
    private static ReadOnlySpan<byte> Record => [98, 87, 76, 65];
    private static ReadOnlySpan<byte> LegacyRecord => [12, 33, 44, 55];

    internal static byte[] Write(string file, SessionTable table)
    {
        var rows = Each(table.Execute("tab2list", [])).ToArray();
        using var stream = new MemoryStream();
        stream.Write(Closed);
        string name = "asn1_" + Path.GetFileNameWithoutExtension(file);
        object[] header =
        [
            new object[] { "name", name },
            new object[] { "type", "set" },
            new object[] { "protection", "protected" },
            new object[] { "named_table", "false" },
            new object[] { "keypos", (long)KeyPosition },
            new object[] { "size", (long)rows.Length },
            new object[] { "major_version", (long)MajorVersion },
            new object[] { "minor_version", 0L },
            new object[] { "extended_info", Empty }
        ];
        WriteTerm(stream, header);
        foreach (object row in rows)
        {
            WriteTerm(stream, row);
        }

        return stream.ToArray();
    }

    private static void WriteTerm(Stream stream, object value)
    {
        byte[] bytes = ExternalTermFormat.Encode(ToTerm(value));
        Span<byte> size = stackalloc byte[SizeWidth];
        BinaryPrimitives.WriteInt32BigEndian(size, bytes.Length);
        stream.Write(size);
        stream.Write(Record);
        if (bytes.Length >= LargeRecord)
        {
            stream.Write(MD5.HashData(size));
        }

        stream.Write(bytes);
    }

    internal static SessionTable? Read(ReadOnlySpan<byte> input)
    {
        try
        {
            if (!input.StartsWith(Closed) && !input.StartsWith(Opened))
            {
                return null;
            }

            input = input[Closed.Length..];
            int budget = 1;
            if (ReadTerm(ref input, ref budget) is not TupleTerm header)
            {
                return null;
            }

            var info = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var field in header.Items)
            {
                if (field is TupleTerm { Items: [Atom key, var value] })
                {
                    info.Add(key.Name, value);
                }
            }

            if (info.GetValueOrDefault("type") is not Atom { Name: "set" }
                || info.GetValueOrDefault("name") is not Atom
                || info.GetValueOrDefault("named_table") is not Atom { Name: "false" }
                || info.GetValueOrDefault("protection") is not Atom { Name: "protected" }
                || !Term.I(KeyPosition).Equals(info.GetValueOrDefault("keypos"))
                || info.GetValueOrDefault("size") is not Integer
                || info.GetValueOrDefault("extended_info") is not (null or Nil)
                || info.GetValueOrDefault("major_version", Term.I(0)) is not Integer version
                || version.Value > MajorVersion)
            {
                return null;
            }

            var table = new SessionTable(KeyPosition, false);
            // asn1_db uses file2tab/1 (verify=false). The header count is
            // checked only for verify=true. Keep complete rows from a short log.
            budget = ObjectsPerChunk;
            while (!input.IsEmpty)
            {
                int remaining = budget;
                Term? term = ReadTerm(ref input, ref budget);
                if (term is null)
                {
                    if (input.IsEmpty || remaining == ObjectsPerChunk)
                    {
                        break;
                    }

                    budget = ObjectsPerChunk;
                    continue;
                }

                if (budget == 0)
                {
                    budget = ObjectsPerChunk;
                }


                if (term is not TupleTerm { Items.Count: >= KeyPosition } row)
                {
                    return null;
                }

                table.Execute("insert", [table, ToValue(row)]);
            }

            return table;
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or FormatException
            or ErlangException or OverflowException or NotSupportedException or EndOfStreamException)
        {
            return null;
        }
    }

    private static Term? ReadTerm(ref ReadOnlySpan<byte> data, ref int budget)
    {
        // disk_log_1:handle_chunk_ro resynchronizes on the next record
        // marker. Never trust the length of a failed large-record checksum.
        while (budget-- > 0 && data.Length >= RecordHeaderSize)
        {
            var size = data[..SizeWidth];
            int length = BinaryPrimitives.ReadInt32BigEndian(size);
            var afterSize = data[SizeWidth..];
            bool modern = afterSize.StartsWith(Record);
            if (!modern && !afterSize.StartsWith(LegacyRecord))
            {
                data = data[1..];
                continue;
            }

            data = afterSize[Record.Length..];
            if (modern && (uint)length >= LargeRecord)
            {
                var digest = MD5.HashData(size);
                if (data.Length < digest.Length)
                {
                    return null;
                }

                bool valid = data.StartsWith(digest);
                data = data[digest.Length..];
                if (!valid)
                {
                    if (data.IsEmpty)
                    {
                        return null;
                    }

                    data = data[1..];
                    continue;
                }
            }

            if ((uint)length > (uint)data.Length)
            {
                return null;
            }

            // A large item is read by disk_log in its own chunk.
            if (modern && length >= LargeRecord)
            {
                budget = 0;
            }

            Term term = ExternalTermFormat.Decode(data[..length]);
            data = data[length..];

            return term;
        }

        return null;
    }
}
