// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule
{
    private async ValueTask<Term> BuildHeader(Header header)
    {
        var block = new byte[BlockSize];
        var attributes = new SortedDictionary<string, Term>(StringComparer.Ordinal);
        await WriteString(
            block,
            NameOffset,
            NameLength,
            header.Name,
            N.Path,
            attributes
        );
        await WriteOctal(block, ModeOffset, header.Mode);
        await WriteNumber(
            block,
            UserOffset,
            SmallLength,
            header.User,
            N.Uid,
            attributes
        );
        await WriteNumber(
            block,
            GroupOffset,
            SmallLength,
            header.Group,
            N.Gid,
            attributes
        );
        await WriteNumber(
            block,
            SizeOffset,
            LargeLength,
            header.Size,
            N.Size,
            attributes
        );
        await WriteNumber(
            block,
            MtimeOffset,
            LargeLength,
            header.Modified,
            null,
            attributes
        );
        block[TypeOffset] = header.Type;
        await WriteString(
            block,
            LinkOffset,
            NameLength,
            header.Link,
            N.LinkPath,
            attributes
        );
        await WriteString(
            block,
            UnameOffset,
            OwnerLength,
            header.UserName,
            N.Uname,
            attributes
        );
        await WriteString(
            block,
            GnameOffset,
            OwnerLength,
            header.GroupName,
            N.Gname,
            attributes
        );
        await WriteNumber(
            block,
            MajorOffset,
            SmallLength,
            header.Major,
            null,
            attributes
        );
        await WriteNumber(
            block,
            MinorOffset,
            SmallLength,
            header.Minor,
            null,
            attributes
        );
        if (attributes.TryGetValue(N.Path, out var path) && await SetPath(block, path))
            attributes.Remove(N.Path);

        Term extension = attributes.Count == 0 ? Nil.Value : await PaxEntry(header, attributes);
        Magic.CopyTo(block.AsSpan(MagicOffset));
        TarLayout.Version.CopyTo(block.AsSpan(VersionOffset));
        await WriteOctal(block, ChecksumOffset, Checksum(block));

        return Term.List(extension, new BitString(block));
    }

    private async ValueTask<BitString> OctalDigits(BigInteger number)
        => (BitString)await Bif(N.IntegerBinary, new Integer(number), Term.I(8));

    private static void PutDigits(
        byte[] block,
        int offset,
        int length,
        BitString octal
    )
    {
        int zeros = length - 1 - octal.ByteLength;
        block.AsSpan(offset, zeros).Fill((byte)'0');
        octal.ByteSpan.CopyTo(block.AsSpan(offset + zeros));
    }

    private async ValueTask WriteOctal(byte[] block, int offset, BigInteger value)
    {
        var octal = await OctalDigits(value);
        if (octal.ByteLength >= SmallLength) throw Throw(Failure(Term.Tuple(Term.A(N.WriteFailed), Term.A(N.OctalLong))));
        PutDigits(
            block,
            offset,
            SmallLength,
            octal
        );
    }

    private async ValueTask WriteNumber(
        byte[] block,
        int offset,
        int length,
        BigInteger number,
        string? key,
        SortedDictionary<string, Term> attributes
    )
    {
        var octal = await OctalDigits(number);
        if (octal.ByteLength < length)
            PutDigits(
                block,
                offset,
                length,
                octal
            );
        else if (key != null)
            attributes[key] = new Integer(number);
        else
            throw Throw(Failure(Term.Tuple(Term.A(N.WriteFailed), Term.A(N.NumericLong))));
    }

    private static bool Ascii(Term text)
        => text is BitString encoded ? encoded.ByteSpan.IndexOfAnyInRange((byte)128, byte.MaxValue) == -1
            : Cons.Items(text).All(element => element.CompareTo(Term.I(128)) < 0);

    private async ValueTask<BitString> Characters(Term text)
    {
        var decoded = await Call(UnicodeNativeNames.Module, N.Encode, text);

        return decoded as BitString ?? throw new ErlangException(N.BadArg);
    }

    private async ValueTask WriteString(
        byte[] block,
        int offset,
        int length,
        Term text,
        string key,
        SortedDictionary<string, Term> attributes
    )
    {
        if (!Ascii(text) || text is not BitString && Cons.Items(text).Count() > length)
        {
            attributes[key] = text;

            return;
        }

        var encoded = await Characters(text);
        if (encoded.ByteLength > length)
            throw Throw(Failure(Term.Tuple(Term.A(N.WriteString), Term.A(N.StringLong))));
        encoded.ByteSpan.CopyTo(block.AsSpan(offset));
    }

    private async ValueTask<bool> SetPath(byte[] block, Term path)
    {
        if (!Ascii(path) || Cons.Items(path).Count() <= NameLength) return false;
        var encoded = await Characters(path);
        var names = await Filename(N.Split, encoded);
        var parts = Cons.Items(names).Cast<BitString>().ToList();
        if (parts.Count < 2 || parts[^1].ByteLength >= NameLength) return false;
        var prefix = new byte[PrefixLength];
        int written = 0;
        for (int index = 0; index < parts.Count - 1; index++)
        {
            var segment = parts[index];
            if (written + segment.ByteLength + (index > 0 ? 1 : 0) > PrefixLength) return false;
            if (index > 0) prefix[written++] = (byte)'/';
            segment.ByteSpan.CopyTo(prefix.AsSpan(written));
            written += segment.ByteLength;
        }
        parts[^1].ByteSpan.CopyTo(block.AsSpan(NameOffset));
        prefix.CopyTo(block.AsSpan(PrefixOffset));

        return true;
    }
}
