// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.PrimZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.PrimZipLayout;

namespace Erlang;

internal sealed partial class ManagedPrimZip
{
    private async ValueTask<Term> Contents(
        Term archive,
        Term name,
        Term offset,
        Term size
    )
    {
        if (!IsArchive(archive))
            throw Clause(
                N.GetFile,
                GetFileLine,
                name,
                offset,
                size,
                archive
            );
        var zip = (TupleTerm)archive;
        var read = await ReadInput(zip.Items[Input], Pread(offset, size), zip.Items[State]);
        if (read.Data is not BitString { IsBinary: true } block
            || block.ByteLength < FileHeaderLength || Dword(block.ByteSpan, 0) != FileSignature)
            throw Throw(Term.Tuple(Term.A(N.InvalidHeader), name));
        int flags = Word(block.ByteSpan, 6);
        int method = Word(block.ByteSpan, 8);
        int skip = FileHeaderLength + Word(block.ByteSpan, 26) + Word(block.ByteSpan, 28);
        if ((flags & Descriptor) != 0) skip += DescriptorBytes;
        if (skip > block.ByteLength)
            throw Throw(Term.Tuple(Term.A(N.InvalidOffset), name));
        var data = block.SliceBits(skip * Unit, block.BitLength - skip * Unit);
        if (method == Stored) return data;
        if (method != Deflated)
            throw Throw(Term.Tuple(Term.A(N.Unsupported), name, Term.I(method)));
        var stream = zip.Items[StreamIndex];
        Term status = await Call(
            Z.Module,
            Z.InflateInit,
            stream,
            Term.I(RawInflate)
        );
        if (status is not Atom { Name: F.Ok }) throw Match(status);
        Term result = await Call(
            Z.Module,
            Z.Inflate,
            stream,
            data
        );
        try
        {
            _ = await Call(Z.Module, Z.InflateEnd, stream);
        }
        catch (ErlangException)
        {
            // get_z_all/4 catches only the final inflateEnd/1 outcome.
        }

        return await Bif(N.IolistToBinary, result);
    }

    private static TupleTerm Info(
        Term size,
        Term type,
        Term time,
        int mode
    )
        => Term.Tuple(
            Term.A(N.FileInfo),
            size,
            type,
            Term.A(N.ReadWrite),
            time,
            time,
            time,
            Term.I(mode),
            Term.I(1),
            Term.I(0),
            Term.I(0),
            Term.I(0),
            Term.I(0),
            Term.I(0)
        );

    private Term Metadata(Term name, Term fields)
    {
        if (fields is not TupleTerm { Items.Count: DirectoryFields } header
            || header.Items[0] is not Atom { Name: N.Central })
            throw Clause(
                N.ToInfo,
                ToInfoLine,
                name,
                fields,
                new BitString([])
            );
        if (header.Items[TimeIndex] is not Integer time || header.Items[DateIndex] is not Integer date)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        int d = (int)(date.Value & ushort.MaxValue);
        int t = (int)(time.Value & ushort.MaxValue);
        var stamp = Term.Tuple(
            Term.Tuple(Term.I(FirstYear + (d >> 9)), Term.I((d >> 5) & 15), Term.I(d & 31)),
            Term.Tuple(Term.I(t >> 11), Term.I((t >> 5) & 63), Term.I(Math.Min(2 * (t & 31), 59)))
        );
        if (name is not Cons first) throw Clause(N.Last, LastLine, name);
        Term tail = first.Tail, last = first.Head;
        while (tail is Cons cell)
        {
            last = cell.Head;
            tail = cell.Tail;
        }
        if (tail is not Nil) throw Clause(
            N.Last,
            LastLine + 2,
            last,
            tail
        );
        var kind = last.Equals(Term.I('/')) ? F.Directory : N.Regular;

        return Info(
            header.Items[SizeIndex],
            Term.A(kind),
            stamp,
            Mode
        );
    }
}
