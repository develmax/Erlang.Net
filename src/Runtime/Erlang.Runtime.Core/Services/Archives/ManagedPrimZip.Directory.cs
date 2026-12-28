// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using F = Erlang.LocalFileNames;
using N = Erlang.PrimZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.PrimZipLayout;

namespace Erlang;

internal sealed partial class ManagedPrimZip
{
    private readonly record struct DirectoryEnd(
        int Count,
        uint Size,
        uint Offset,
        Term State
    );
    private readonly record struct CentralFile(Term Name, long Offset, TupleTerm Fields);

    private static int Word(ReadOnlySpan<byte> bytes, int position)
        => BinaryPrimitives.ReadUInt16LittleEndian(bytes[position..]);

    private static uint Dword(ReadOnlySpan<byte> bytes, int position)
        => BinaryPrimitives.ReadUInt32LittleEndian(bytes[position..]);

    private static Term SeekEnd(int bytes) => Term.Tuple(Term.A(N.Seek), Term.A(F.Eof), Term.I(-bytes));

    private static Term Pread(Term offset, Term length) => Term.Tuple(Term.A(F.Pread), offset, length);

    private async ValueTask<(Term Data, Term State)> ReadInput(Term input, Term request, Term state)
    {
        Term result = await Apply(input, request, state);
        if (result is not TupleTerm { Items: [var data, var next] }) throw Match(result);

        return (data, next);
    }

    private async ValueTask<DirectoryEnd> FindEnd(Term input, Term initial)
    {
        Term state = initial;
        for (int bytes = EndLength; bytes <= MaximumSearch; bytes *= 2)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            state = await Apply(input, SeekEnd(bytes), state);
            var read = await ReadInput(input, Term.Tuple(Term.A(F.Read), Term.I(bytes)), state);
            state = read.State;
            if (read.Data is not BitString { IsBinary: true } binary) continue;
            if (FindMarker(binary.ByteSpan, state) is { } found) return found;
        }
        throw Throw(Term.A(N.InvalidEnd));
    }

    private static DirectoryEnd? FindMarker(ReadOnlySpan<byte> bytes, Term state)
    {
        // OTP searches forward within successive doubled windows. The first
        // signature in the current window is final, including a malformed one.
        while (bytes.Length >= sizeof(uint))
        {
            if (Dword(bytes, 0) == EndSignature)
            {
                if (bytes.Length < EndLength || bytes.Length != EndLength + Word(bytes, 20))
                    throw Throw(Term.A(N.InvalidEnd));

                return new DirectoryEnd(
                    Word(bytes, 10),
                    Dword(bytes, 12),
                    Dword(bytes, 16),
                    state
                );
            }
            if (bytes.Length - 1 <= EndLength - sizeof(uint)) break;
            bytes = bytes[1..];
        }

        return null;
    }

    private async ValueTask<Term> Directory(TupleTerm original, FunctionTerm filter, Term acc)
    {
        Term input = original.Items[Input];
        var end = await FindEnd(input, original.Items[State]);
        var content = await ReadInput(input, Pread(Term.I(end.Offset), Term.I(end.Size)), end.State);
        var archive = Archive(
            Nil.Value,
            original.Items[StreamIndex],
            input,
            content.State
        );
        if (end.Count == 0) return Success(archive, acc);
        if (content.Data is not BitString { IsBinary: true } binary)
            throw Throw(Term.A(N.InvalidDirectory));
        var directory = binary.ToArray();
        int index = 0;
        var current = Header(directory, ref index);
        Term output = Nil.Value;
        for (int remaining = end.Count; remaining > 0; remaining--)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            // Each local read spans to the next local header or to the start
            // of the directory, even if a compressed-size field disagrees.
            var next = remaining > 1 ? Header(directory, ref index) : default;
            long size = (remaining > 1 ? next.Offset : end.Offset) - current.Offset;
            var getInfo = Functions.Bind(N.Info, current.Name, current.Fields);
            var getData = Functions.Bind(
                N.Payload,
                archive,
                current.Name,
                Term.I(current.Offset),
                Term.I(size)
            );
            var file = Entry(current.Name, getInfo, getData);
            var decision = await Decide(filter, file, acc);
            output = Include(
                decision.Include,
                file,
                output,
                true
            );
            acc = decision.Next;
            if (!Continue(decision.Continue)) return Success(original, acc);
            current = next;
        }

        return Finish(archive, Reverse(output), acc);
    }

    private static CentralFile Header(ReadOnlySpan<byte> directory, ref int index)
    {
        var bytes = directory[index..];
        if (bytes.Length < HeaderLength || Dword(bytes, 0) != DirectorySignature)
            throw Throw(Term.A(N.InvalidDirectory));
        int name = Word(bytes, 28), extra = Word(bytes, 30), comment = Word(bytes, 32);
        int length = HeaderLength + name + extra + comment;
        if (bytes.Length < length) throw Throw(Term.A(N.InvalidDirectory));
        long offset = Dword(bytes, 42);
        var fields = Term.Tuple(
            Term.A(N.Central),
            Term.I(Word(bytes, 4)),
            Term.I(Word(bytes, 6)),
            Term.I(Word(bytes, 8)),
            Term.I(Word(bytes, 10)),
            Term.I(Word(bytes, 12)),
            Term.I(Word(bytes, 14)),
            Term.I(Dword(bytes, 16)),
            Term.I(Dword(bytes, 20)),
            Term.I(Dword(bytes, 24)),
            Term.I(name),
            Term.I(extra),
            Term.I(comment),
            Term.I(Word(bytes, 34)),
            Term.I(Word(bytes, 36)),
            Term.I(Dword(bytes, 38)),
            Term.I(offset)
        );
        // binary_to_list/1 is byte preserving. The UTF-8 flag has no special
        // meaning in this preloaded module.
        Term filename = Nil.Value;
        for (int k = HeaderLength + name - 1; k >= HeaderLength; --k)
            filename = new Cons(Term.I(bytes[k]), filename);
        index += length;

        return new CentralFile(filename, offset, fields);
    }
}
