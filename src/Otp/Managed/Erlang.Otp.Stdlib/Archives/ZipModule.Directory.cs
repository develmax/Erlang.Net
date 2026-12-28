// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    private sealed class Header
    {
        internal int Version;
        internal bool Central;
        internal int Creator;
        internal int SystemId;
        internal int Disk;
        internal int InternalAttributes;
        internal int Flags;
        internal int Method;
        internal int Time;
        internal int Date;
        internal uint Checksum;
        internal BigInteger Compressed;
        internal BigInteger Original;
        internal Term ModifiedTime = Term.A(N.Undefined);
        internal Term AccessedTime = Term.A(N.Undefined);
        internal Term CreatedTime = Term.A(N.Undefined);
        internal Term Uid = Term.I(0);
        internal Term Gid = Term.I(0);
        internal int NameLength;
        internal int ExtraLength;
        internal int CommentLength;
        internal bool Unix;
        internal uint Attributes;
        internal BigInteger Offset;
    }

    private sealed record Directory(Term Comment, List<Term> Entries);

    private static TupleTerm Comment(Term value) => Term.Tuple(Term.A(N.ArchiveComment), value);

    private async ValueTask<Term> ListDirectory(Term source, Term arguments)
    {
        Options settings;
        using (Frame(N.DoList, 2, 727))
            settings = await Parse(Operation.List, source, arguments);
        InputChannel input;
        using (Frame(N.DoList, 2, 732))
            input = new(this, settings.Input, await DeviceOpen(settings.Input, source, settings.Modes()));
        Directory directory;
        try
        {
            using var frame = Frame(N.DoList, 2, 734);
            directory = await Central(input, settings, Operation.List);
        }
        finally
        {
            _ = await input.Close();
        }
        if (settings.Skip)
        {
            using var frame = Frame(N.DoList, 2, 738);
            var filtered = new List<Term>();
            foreach (Term item in directory.Entries)
            {
                if (item is not TupleTerm entry)
                {
                    using var filter = context.EnterGeneratedFunction(
                        ListModuleNames.Module,
                        N.ListFilter,
                        2,
                        Location(2527, N.ListsSource),
                        new object()
                    );
                    throw Clause(N.FilterDirectories, 739, item);
                }
                if (!await IsDirectory(entry.Items[EntryName])) filtered.Add(item);
            }
            directory = directory with { Entries = filtered };
        }
        var entries = Cons.From(directory.Entries);

        return Success(settings.Names ? entries : new Cons(Comment(directory.Comment), entries));
    }

    private async ValueTask<Directory> Central(InputChannel input, Options settings, Operation operation)
    {
        BigInteger size = await input.Length();
        EndRecord end;
        using (Frame(N.CentralDir, 4, 1910))
            end = await FindEnd(input, (int)BigInteger.Min(SearchLimit, size));
        if (end.Disk != 0) throw Throw(N.Multiple);
        await input.Seek(N.Bof, end.Offset);
        Term comment = await Heuristic(end.Comment);
        bool print = operation is Operation.Short or Operation.Long;
        if (print) await PrintComment(comment);
        var entries = new List<Term>();
        for (BigInteger remaining = end.Count; remaining > 0; remaining--)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var block = await input.Read(CentralLength);
            if (block is not BitString central || central.ByteLength < sizeof(uint) || U32(central.ByteSpan) != CentralSignature)
                throw Throw(N.BadDirectory);
            var header = ParseHeader(central.ByteSpan, true);
            var text = await input.Read(header.NameLength + header.ExtraLength + header.CommentLength);
            var (name, extra, note) = await NameAndExtras(header, text, true);
            using (Frame(N.GetCentralLoop, 5, 1941))
                Update(header, extra, settings);
            if (print)
            {
                if (operation == Operation.Short)
                    await PrintName(name);
                else
                    await PrintHeader(
                        new Integer(header.Compressed),
                        await ModifiedDate(header),
                        new Integer(header.Original),
                        name,
                        note
                    );
                continue;
            }
            if (settings.Names)
            {
                entries.Add(name);
                continue;
            }
            using var frame = Frame(N.GetCentralLoop, 5, 1942);
            var entry = await PublicEntry(header, name, note);
            entries.Add(operation == Operation.List ? entry
                : Term.Tuple(entry, Term.Tuple(Term.A(N.ExtraHeader), Term.I(header.Checksum))));
        }

        return new Directory(comment, entries);
    }

    private async ValueTask<TupleTerm> PublicEntry(Header header, Term name, Term note)
    {
        using var frame = Frame(N.ListedInfo, 5, 2190);
        bool directory = await IsDirectory(name);
        int mode = header.Unix ? (int)(header.Attributes >> 16) & Permissions : directory ? DirectoryMode : RegularMode;
        Term modified = await ModifiedDate(header);
        Term accessed = await AccessedDate(header);
        Term created = await CreatedDate(header);
        var info = Metadata(
            new Integer(header.Original),
            directory,
            accessed,
            modified,
            created,
            mode,
            header.Uid,
            header.Gid
        );

        return Term.Tuple(
            Term.A(N.Header),
            name,
            info,
            note,
            new Integer(header.Offset),
            new Integer(header.Compressed)
        );
    }

    private static ushort U16(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16LittleEndian(data);

    private static uint U32(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);

    private static ulong U64(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt64LittleEndian(data);

    private static Header ParseHeader(ReadOnlySpan<byte> data, bool central)
    {
        if (data.Length != (central ? CentralLength : LocalLength))
            throw Throw(central ? N.BadCentralHeader : N.BadLocalHeader);
        var header = new Header();
        if (central)
        {
            header.Central = true;
            header.Creator = data[4];
            header.SystemId = data[5];
            header.Unix = data[5] == OsUnix;
            header.Disk = U16(data[34..]);
            header.InternalAttributes = U16(data[36..]);
            header.CommentLength = U16(data[32..]);
            header.Attributes = U32(data[38..]);
            header.Offset = U32(data[42..]);
            data = data[2..];
        }
        header.Version = U16(data[4..]);
        header.Flags = U16(data[6..]);
        header.Method = U16(data[8..]);
        header.Time = U16(data[10..]);
        header.Date = U16(data[12..]);
        header.Checksum = U32(data[CrcOffset..]);
        header.Compressed = U32(data[18..]);
        header.Original = U32(data[22..]);
        header.NameLength = U16(data[26..]);
        header.ExtraLength = U16(data[28..]);

        return header;
    }

    private async ValueTask<(Term Name, BitString Extra, Term Comment)> NameAndExtras(Header header, Term value, bool central)
    {
        try
        {
            int offset = header.NameLength + header.ExtraLength;
            if (value is not BitString binary || binary.ByteLength != offset + header.CommentLength)
                throw Match(value);
            var data = new BitString(binary.ByteSpan[..header.NameLength]);
            var extra = new BitString(binary.ByteSpan[header.NameLength..offset]);
            var name = (header.Flags & Utf8) == 0 ? Latin1(data) : await Call(UnicodeNativeNames.Module, N.Decode, data);
            if (name is not (Cons or Nil)) throw Choice(name);
            if (!central) name = await Sanitize(name);
            var comment = central ? await Heuristic(new BitString(binary.ByteSpan[offset..])) : Nil.Value;

            return (name, extra, comment);
        }
        catch (ErlangException)
        {
            throw Throw(central ? N.BadDirectory : N.BadFile);
        }
    }
}
