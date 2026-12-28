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
    private static bool IsZeroBlock(BitString bytes)
        => bytes.ByteLength == BlockSize && !bytes.ByteSpan.ContainsAnyExcept((byte)0);

    private async ValueTask<BitString?> ReadBlock(Reader reader)
    {
        using var frame = Frame(N.ReadBlock, 1, 1382);
        var result = await Read(reader, Term.I(BlockSize));
        if (result is Atom { Name: N.Eof }) throw Throw(Failure(result));
        if (IsError(result)) throw Throw(result);
        if (result is not TupleTerm { Items: [Atom { Name: F.Ok }, BitString first] }) throw Choice(result);
        if (!IsZeroBlock(first)) return first;

        var end = await Read(reader, Term.I(BlockSize));
        if (end is Atom { Name: N.Eof }) return null;
        if (IsError(end)) throw Throw(end);
        if (end is not TupleTerm { Items: [Atom { Name: F.Ok }, BitString last] }) throw Choice(end);
        if (!IsZeroBlock(last)) throw Throw(Failure(Term.A(N.InvalidEnd)));

        return null;
    }

    private async ValueTask<Member?> GetHeader(Reader reader)
    {
        var block = await ReadBlock(reader);
        if (block is null or { ByteLength: 0 }) return null;
        if (block.ByteLength != BlockSize) throw Throw(Failure(Term.A(N.Eof)));
        if (reader.Position is not Integer pos || pos.Value % BlockSize != 0)
            throw Throw(Term.Tuple(Term.A(F.Error), Term.A(N.Misaligned), reader.Position));
        var checksum = Octal(block.ByteSpan.Slice(ChecksumOffset, SmallLength));
        if (checksum != Checksum(block.ByteSpan) && checksum != Checksum(block.ByteSpan, true))
            throw Throw(Failure(Term.A(N.Header)));
        var modified = Numeric(block.ByteSpan.Slice(MtimeOffset, LargeLength));
        var header = new Header
        {
            Name = await ParseString(block.ByteSpan.Slice(NameOffset, NameLength)),
            Mode = Numeric(block.ByteSpan.Slice(ModeOffset, SmallLength)),
            User = Numeric(block.ByteSpan.Slice(UserOffset, SmallLength)),
            Group = Numeric(block.ByteSpan.Slice(GroupOffset, SmallLength)),
            Size = Numeric(block.ByteSpan.Slice(SizeOffset, LargeLength)),
            Modified = modified,
            Accessed = modified,
            Created = modified,
            Type = block.ByteSpan[TypeOffset],
            Link = await ParseString(block.ByteSpan.Slice(LinkOffset, NameLength))
        };
        bool gnu = block.ByteSpan[MagicOffset..].StartsWith(GnuMagic)
            && block.ByteSpan[VersionOffset..].StartsWith(GnuVersion);
        if (gnu || block.ByteSpan[MagicOffset..].StartsWith(Magic))
            await UnpackModern(header, block, gnu);
        else
            header.Name = await Filename(N.Join, Term.List(header.Name));
        if (header.Type is SymlinkType or HardLinkType or DirectoryType) header.Size = 0;

        List<Extent>? extents = null;
        if (header.Type == SparseType)
        {
            var sparse = SparseEntries(block.ByteSpan.Slice(GnuSparseOffset, SparseLength * GnuInitialEntries + 1));
            header.Size = Numeric(block.ByteSpan.Slice(GnuRealSizeOffset, LargeLength));
            extents = await ReadSparseMap(sparse, reader);
            ValidateSparse(extents, header.Size);
        }

        return new Member(reader, header, extents);
    }

    private async ValueTask UnpackModern(Header header, BitString block, bool gnu)
    {
        header.UserName = await ParseString(block.ByteSpan.Slice(UnameOffset, OwnerLength));
        header.GroupName = await ParseString(block.ByteSpan.Slice(GnameOffset, OwnerLength));
        if (header.Type is CharacterType or BlockType)
        {
            header.Major = Numeric(block.ByteSpan.Slice(MajorOffset, SmallLength));
            header.Minor = Numeric(block.ByteSpan.Slice(MinorOffset, SmallLength));
        }
        Term prefix = Nil.Value;
        if (!gnu)
        {
            bool star = block.ByteSpan[StarTrailerOffset..].SequenceEqual(StarTrailer);
            prefix = await ParseString(block.ByteSpan.Slice(PrefixOffset, star ? StarPrefixLength : PrefixLength));
            if (star)
            {
                header.Accessed = Numeric(block.ByteSpan.Slice(StarAtimeOffset, LargeLength));
                header.Created = Numeric(block.ByteSpan.Slice(StarCtimeOffset, LargeLength));
            }
        }
        header.Name = prefix is Nil ? await Filename(N.Join, Term.List(header.Name))
            : header.Name is Nil ? await Filename(N.Join, Term.List(prefix))
            : await Filename(N.Join, prefix, header.Name);
    }
}
