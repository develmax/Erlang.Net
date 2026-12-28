// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    private static uint Low32(BigInteger value) => (uint)(value & uint.MaxValue);

    private static ulong Low64(BigInteger value) => (ulong)(value & ulong.MaxValue);

    private static BitString Bytes(Action<BinaryWriter> action)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        action(writer);

        return new BitString(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    private static BitString PackHeader(Header header, bool central)
        => Bytes(writer =>
        {
            writer.Write(central ? CentralSignature : LocalSignature);
            if (central)
            {
                writer.Write((byte)MadeBy);
                writer.Write((byte)OsUnix);
            }
            bool large = header.Original >= uint.MaxValue;
            writer.Write((ushort)(central && header.Offset >= uint.MaxValue ? Zip64Version : header.Version));
            writer.Write((ushort)header.Flags);
            writer.Write((ushort)header.Method);
            writer.Write((ushort)header.Time);
            writer.Write((ushort)header.Date);
            writer.Write(central ? header.Checksum : uint.MaxValue);
            writer.Write(!central || large ? uint.MaxValue : Low32(header.Compressed));
            writer.Write(large ? uint.MaxValue : Low32(header.Original));
            writer.Write((ushort)header.NameLength);
            writer.Write((ushort)header.ExtraLength);
            if (!central) return;
            writer.Write((ushort)0); // comment
            writer.Write((ushort)0); // disk
            writer.Write((ushort)0); // internal attributes
            writer.Write(header.Attributes);
            writer.Write((uint)BigInteger.Min(uint.MaxValue, header.Offset));
        });

    private static BitString ExtraBytes(Header header, Options settings, bool central)
        => Bytes(writer =>
        {
            bool sizes = header.Original >= uint.MaxValue;
            bool offset = central && header.Offset >= uint.MaxValue;
            if (sizes || offset)
            {
                writer.Write((ushort)Zip64);
                writer.Write((ushort)((sizes ? 2 : 0) * sizeof(ulong) + (offset ? sizeof(ulong) : 0)));
                if (sizes)
                {
                    writer.Write(Low64(header.Original));
                    writer.Write(Low64(header.Compressed));
                }
                if (offset) writer.Write(Low64(header.Offset));
            }
            if (settings.Extended)
            {
                bool modified = header.ModifiedTime is Integer;
                bool accessed = !central && header.AccessedTime is Integer;
                writer.Write((ushort)ExtendedTime);
                writer.Write((ushort)(1 + sizeof(uint) * ((modified ? 1 : 0) + (accessed ? 1 : 0))));
                writer.Write((byte)((modified ? 1 : 0) | (accessed ? 2 : 0)));
                if (modified) writer.Write(Low32(Number(header.ModifiedTime)));
                if (accessed) writer.Write(Low32(Number(header.AccessedTime)));
            }
            if (!settings.Owners || header.Uid is Atom { Name: N.Undefined } || header.Gid is Atom { Name: N.Undefined }) return;
            writer.Write((ushort)Unix3);
            writer.Write((ushort)(3 + 2 * sizeof(uint)));
            writer.Write((byte)1);
            writer.Write((byte)sizeof(uint));
            writer.Write(Low32(Number(header.Uid)));
            writer.Write((byte)sizeof(uint));
            writer.Write(Low32(Number(header.Gid)));
        });

    private static async ValueTask WriteDirectory(
        List<WrittenEntry> entries,
        OutputChannel output,
        BigInteger position,
        BitString comment,
        Options settings
    )
    {
        BigInteger length = 0;
        foreach (var (name, header) in entries)
        {
            var extra = ExtraBytes(header, settings, true);
            header.ExtraLength = extra.ByteLength;
            await output.Write(Term.List(PackHeader(header, true), name, extra));
            length += CentralLength + header.NameLength + header.ExtraLength;
        }
        if (entries.Count >= ushort.MaxValue || length >= uint.MaxValue || position >= uint.MaxValue)
        {
            await output.Write(Bytes(writer =>
            {
                writer.Write(End64Signature);
                writer.Write((ulong)End64Length);
                writer.Write((byte)MadeBy);
                writer.Write((byte)OsUnix);
                writer.Write((ushort)Zip64Version);
                writer.Write(0u);
                writer.Write(0u);
                writer.Write((ulong)entries.Count);
                writer.Write((ulong)entries.Count);
                writer.Write(Low64(length));
                writer.Write(Low64(position));
            }));
            await output.Write(Bytes(writer =>
            {
                writer.Write(LocatorSignature);
                writer.Write(0u);
                writer.Write(Low64(position + length));
                writer.Write(1u);
            }));
        }
        var end = Bytes(writer =>
        {
            writer.Write(EndSignature);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)Math.Min(entries.Count, ushort.MaxValue));
            writer.Write((ushort)Math.Min(entries.Count, ushort.MaxValue));
            writer.Write((uint)BigInteger.Min(length, uint.MaxValue));
            writer.Write((uint)BigInteger.Min(position, uint.MaxValue));
            writer.Write((ushort)comment.ByteLength);
        });
        await output.Write(Term.List(end, comment));
    }
}
