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
    private async ValueTask<Term> MemoryDevice(Term command, Term state)
    {
        switch (command)
        {
            case TupleTerm { Items: [Atom { Name: N.FileInfo }, var file] }:
                return await MemoryInfo(file);
            case TupleTerm { Items: [Atom { Name: N.FileInfo }, var file, var options] }:
                var info = await MemoryInfo(file);
                var mode = await Call(
                    ProplistModuleNames.Module,
                    N.GetValue,
                    Term.A(N.Time),
                    options,
                    Term.A(N.Local)
                );
                if (mode is Atom { Name: N.Local }) return info;
                if (mode is not Atom { Name: N.Posix }) throw Choice(mode);
                var fields = info.Items.ToArray();
                fields[Accessed] = await Posix(fields[Accessed]);
                fields[Modified] = await Posix(fields[Modified]);
                fields[Created] = await Posix(fields[Created]);

                return Term.Tuple(fields);
            case TupleTerm { Items: [Atom { Name: F.Open }, var file, _] }:
                var data = file switch
                {
                    TupleTerm { Items: [_, BitString { IsBinary: true } value, _] } => value,
                    TupleTerm { Items: [_, _, BitString { IsBinary: true } value] } => value,
                    TupleTerm { Items: [_, BitString { IsBinary: true } value] } => value,
                    BitString { IsBinary: true } value => value,
                    Cons or Nil => new BitString([]),
                    _ => throw Clause(
                        N.Input,
                        2693,
                        command,
                        state
                    )
                };

                return Term.Tuple(Term.I(0), data);
            case TupleTerm { Items: [Atom { Name: N.List }, _] }:
                return Nil.Value;
            case TupleTerm { Items: [Atom { Name: N.SetInfo }, _, _] or [Atom { Name: N.SetInfo }, _, _, _] }:
            case Atom { Name: N.Flush }:
                return state;
            case TupleTerm { Items: [Atom { Name: N.EnsurePath }, var directory] }:
                return Term.Tuple(directory, new BitString([]));
            case TupleTerm { Items: [Atom { Name: N.Delay }, var callback] }:
                return await Apply(callback, state);
            case TupleTerm { Items: [Atom { Name: F.Seek }, var location, var offset] }:
                var updated = Pair(await MemoryDevice(Term.Tuple(Term.A(N.Seek), location, offset), state));

                return Term.Tuple(updated.Items[0], updated);
        }
        if (state is not TupleTerm { Items: [var position, var source] })
            throw Clause(
                N.Input,
                2693,
                command,
                state
            );

        return command switch
        {
            TupleTerm { Items: [Atom { Name: F.Read }, var length] } =>
                await ReadMemory(
                    state,
                    source,
                    position,
                    length,
                    false
                ),
            TupleTerm { Items: [Atom { Name: F.Pread }, var offset, var length] } =>
                await ReadMemory(
                    state,
                    source,
                    offset,
                    length,
                    true
                ),
            TupleTerm { Items: [Atom { Name: N.Seek }, Atom { Name: N.Bof }, var offset] } =>
                Term.Tuple(offset, source),
            TupleTerm { Items: [Atom { Name: N.Seek }, Atom { Name: N.Cur }, var offset] } =>
                Term.Tuple(await Add(position, offset), source),
            TupleTerm { Items: [Atom { Name: N.Seek }, Atom { Name: F.Eof }, var offset] } when source is BitString binary =>
                Term.Tuple(await Add(Term.I(binary.ByteLength), offset), source),
            TupleTerm { Items: [Atom { Name: F.Pwrite }, var offset, var bytes] } =>
                Term.Tuple(position, await Replace(source, offset, bytes)),
            TupleTerm { Items: [Atom { Name: F.Write }, var bytes] } =>
                Term.Tuple(await Add(position, await Bif(N.IoSize, bytes)), await Replace(source, position, bytes)),
            TupleTerm { Items: [Atom { Name: F.Close }, var name] } => Term.Tuple(name, source),
            Atom { Name: F.Close } => source,
            _ => throw Clause(
                N.Input,
                2693,
                command,
                state
            )
        };
    }

    private async ValueTask<TupleTerm> MemoryInfo(Term file)
    {
        while (file is TupleTerm { Items: [_, var data] }) file = data;
        if (file is TupleTerm { Items: [_, var first, var last] })
        {
            if (FileInfo(last)) return (TupleTerm)last;
            if (FileInfo(first)) return (TupleTerm)first;
        }
        bool directory = file is Atom { Name: F.Directory };
        int length = file switch
        {
            BitString { IsBinary: true } binary => binary.ByteLength,
            Cons or Nil or Atom { Name: F.Directory } => 0,
            _ => throw Error(
                N.Input,
                2,
                2711,
                Term.A(ErlangErrorReasons.IfClause)
            )
        };
        var now = await Call(CalendarLibraryNames.Module, N.LocalTime);

        return Metadata(
            Term.I(length),
            directory,
            now,
            now,
            now,
            directory ? DirectoryMode : RegularMode,
            Term.I(0),
            Term.I(0)
        );
    }

    private ValueTask<Term> Add(Term left, Term right)
        => left is Integer one && right is Integer two
            ? ValueTask.FromResult<Term>(new Integer(one.Value + two.Value)) : Bif(N.Add, left, right);

    private async ValueTask<Term> ReadMemory(
        Term state,
        Term source,
        Term start,
        Term length,
        bool positioned
    )
    {
        Term eof = Term.A(F.Eof);
        if (!positioned && source is BitString input && start.CompareTo(Term.I(input.ByteLength)) >= 0)
            return Term.Tuple(eof, Term.Tuple(await Add(start, length), source));
        if (source is BitString binary && start is Integer position && position.Value >= 0 && position.Value <= binary.ByteLength)
        {
            BigInteger count = length is Integer size ? size.Value : -1;
            int offset = (int)position.Value;
            int remaining = binary.ByteLength - offset;
            if (!positioned && binary.IsBinary && (count > remaining || length is FloatTerm real && real.Value > remaining))
                count = remaining;
            if (count >= 0 && count <= remaining && binary.IsBinary)
            {
                var read = binary.SliceBits(offset * BitStringLayout.BitsPerByte, (int)count * BitStringLayout.BitsPerByte);

                return Term.Tuple(read, Term.Tuple(new Integer(offset + count), source));
            }
        }
        if (positioned) return Term.Tuple(eof, state);
        throw Error(
            N.Input,
            2,
            2749,
            Match(source).Reason
        );
    }

    private async ValueTask<Term> Replace(Term source, Term position, Term data)
    {
        if (source is not BitString { IsBinary: true } bytes || position is not Integer start
            || start.Value.Sign < 0 || start.Value > bytes.ByteLength)
            return await Bif(N.SplitBinary, source, position);
        var update = await Binary(data);
        int offset = (int)start.Value;
        if (offset + update.ByteLength > MaxMemory) throw new ErlangException(N.SystemLimit);
        byte[] result = new byte[Math.Max(bytes.ByteLength, offset + update.ByteLength)];
        bytes.ByteSpan.CopyTo(result);
        update.ByteSpan.CopyTo(result.AsSpan(offset));

        return new BitString(result);
    }
}
