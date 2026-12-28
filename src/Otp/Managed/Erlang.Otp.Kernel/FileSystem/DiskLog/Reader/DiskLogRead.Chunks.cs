// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server,wrap_log_reader}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using H = Erlang.DiskLogLayout;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogRead
{
    private async ValueTask<Term> Chunk(Reader reader, Term count)
    {
        BigInteger discarded = 0;
        Term? unpublished = null;
        try
        {
            while (true)
            {
                await context.ReduceAsync();
                var path = await Extension(reader.File, reader.Number);
                var chunk = await ReadChunk(reader, path, count);
                switch (chunk)
                {
                    case Atom { Name: K.Eof }:
                        if (reader.First is Atom { Name: N.One }) return T(reader.Encode(), chunk);
                        var next = await Next(reader, path);
                        if (next is not TupleTerm { Items: [Atom { Name: K.Ok }, var opened] })
                        {
                            if (next is TupleTerm { Items: [TupleTerm, Atom { Name: K.Eof }] }) unpublished = null;

                            return next;
                        }
                        // No reply has exposed the new descriptor yet. If the
                        // next member is empty we may switch files again.
                        var fresh = Reader.Parse(opened, () => Choice(next));
                        unpublished = fresh.Descriptor;
                        _ = await File(F.Close, reader.Descriptor);
                        reader = fresh;
                        break;
                    case TupleTerm { Items: [var continuation, var items, var bad] }:
                        reader = reader with { Continuation = continuation };
                        discarded += Value(bad);
                        if (items is Nil) continue;
                        var result = discarded.IsZero ? T(reader.Encode(), items) : T(reader.Encode(), items, new Integer(discarded));
                        unpublished = null;

                        return result;
                    default:
                        return chunk;
                }
            }
        }
        finally
        {
            // A failed transition leaves the caller's original descriptor
            // alone. Any intermediate file has no reachable continuation.
            if (unpublished != null) _ = await File(F.Close, unpublished);
        }
    }

    private async ValueTask<Term> ReadChunk(Reader reader, Term path, Term count)
    {
        var (position, pending) = reader.Continuation switch
        {
            Atom { Name: F.Start } => ((Term)I(0), (Term)Nil.Value),
            TupleTerm { Items: [Atom { Name: D.Continuation }, _, var offset, var bytes] } => (offset, bytes),
            var malformed => throw new ErlangException(T(A(RawFileStateNames.BadRecord), malformed))
        };
        var raw = await Call(
            D.Module,
            D.ChunkReadOnly,
            reader.Descriptor,
            path,
            position,
            pending,
            count
        );
        var decoded = await Call(
            N.Log,
            N.Decode,
            raw,
            A(N.Unused)
        );

        return decoded is TupleTerm { Items: [var c, var items] } && Continuation(c)
            ? T(c, items, I(0)) : decoded;
    }

    private async ValueTask<Term> Next(Reader reader, Term currentPath)
    {
        var index = await Index(reader.File);
        if (index is not TupleTerm { Items: [Atom { Name: K.Ok }, var data] }) return index;
        if (data is not TupleTerm { Items: [_, _, _, Integer number] })
            throw new ErlangException(T(A(ErlangErrorReasons.BadMatch), data));
        var files = number.Value;
        var current = Value(reader.Number);
        if (files.IsZero) throw new ErlangException(ErlangErrorReasons.BadArithmetic);
        var next = (current + 1) % files;
        if (current > files) next = 1;
        else if (next.IsZero && files > 1) next = files;
        else if (current == files)
        {
            var last = await Extension(reader.File, new Integer(current + 1));
            if (await File(D.ReadInfo, last) is TupleTerm { Items: [Atom { Name: K.Ok }, _] })
                next = current + 1;
        }
        var nextNumber = new Integer(next);
        if (next.IsZero || nextNumber.Equals(reader.First)) return T(reader.Encode(), A(K.Eof));

        Term path = await Extension(reader.File, nextNumber);
        Term result = await Modified(path);
        if (result is not TupleTerm { Items: [Atom { Name: K.Ok }, var modified] }) return FileError(path, result);
        var before = await Call(CalendarLibraryNames.Module, N.Time, reader.Modified);
        var after = await Call(CalendarLibraryNames.Module, N.Time, modified);
        if (Value(after) < Value(before)) return Failure(N.Wrapped, currentPath);

        return await OpenFile(reader.File, nextNumber, reader.First);
    }
}
