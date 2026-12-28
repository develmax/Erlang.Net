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
    private ValueTask<Term> Device(bool memory, Term command, Term state)
        => memory ? MemoryDevice(command, state) : FileDevice(command, state);

    private sealed class InputChannel(ZipModule owner, bool memory, Term initial)
    {
        internal Term State { get; private set; } = initial;

        internal async ValueTask<Term> Read(BigInteger count)
        {
            var result = Pair(await owner.Device(memory, Term.Tuple(Term.A(F.Read), new Integer(count)), State));
            State = result.Items[1];

            return result.Items[0];
        }

        internal async ValueTask<BigInteger> Length()
        {
            var result = Pair(await owner.Device(memory, Term.Tuple(Term.A(F.Seek), Term.A(F.Eof), Term.I(0)), State));
            State = result.Items[1];

            return Number(result.Items[0]);
        }

        internal async ValueTask Seek(string location, BigInteger offset)
            => State = await owner.Device(memory, Term.Tuple(Term.A(N.Seek), Term.A(location), new Integer(offset)), State);

        internal ValueTask<Term> Close() => owner.Device(memory, Term.A(F.Close), State);
    }

    // Archive assembly has only one private writer. Grow its unpublished binary
    // in place while keeping the externally visible binary_io/2 immutable.
    private sealed class OutputChannel(
        ZipModule owner,
        bool memory,
        Term name,
        Term initial
    )
    {
        private readonly MemoryStream? contents = memory ? OpenBuffer(initial) : null;
        private Term state = initial;
        private bool closed;

        // binary_io({open, Binary, _}, _) starts at zero and preserves any
        // tail that an in-place write never reaches, including tuple inputs.
        private static MemoryStream OpenBuffer(Term initial)
        {
            var pair = Pair(initial).Items;
            var data = (BitString)pair[1];
            var buffer = new MemoryStream(data.ByteLength);
            buffer.Write(data.ByteSpan);
            buffer.Position = (long)Number(pair[0]);

            return buffer;
        }

        internal async ValueTask Write(Term data)
        {
            if (contents == null)
            {
                state = await owner.Device(false, Term.Tuple(Term.A(F.Write), data), state);

                return;
            }
            var binary = await owner.Binary(data);
            if (contents.Position + binary.ByteLength > MaxMemory)
                throw new ErlangException(N.SystemLimit);
            contents.Write(binary.ByteSpan);
        }

        internal async ValueTask Patch(BigInteger offset, BitString data)
        {
            if (contents == null)
            {
                state = await owner.Device(false, Term.Tuple(Term.A(F.Pwrite), new Integer(offset), data), state);

                return;
            }
            if (offset < 0 || offset > contents.Length) throw new ErlangException(F.Bad);
            long position = contents.Position;
            contents.Position = (long)offset;
            await Write(data);
            contents.Position = position;
        }

        internal async ValueTask End()
        {
            if (contents != null)
                contents.Position = contents.Length;
            else
                state = await owner.Device(false, Term.Tuple(Term.A(N.Seek), Term.A(F.Eof), Term.I(0)), state);
        }

        internal async ValueTask<Term> Close()
        {
            closed = true;
            if (contents == null) return await owner.Device(false, Term.Tuple(Term.A(F.Close), name), state);
            using (contents)
                return Term.Tuple(name, new BitString(contents.GetBuffer().AsSpan(0, (int)contents.Length)));
        }

        internal async ValueTask Abort()
        {
            if (closed) return;
            if (contents != null)
                contents.Dispose();
            else
                _ = await Close();
        }
    }

    private async ValueTask<BitString> Binary(Term value)
        => value is BitString { IsBinary: true } binary ? binary : (BitString)await Bif(N.Iolist, value);

    private static BigInteger Number(Term value) => value is Integer number ? number.Value
        : throw new ErlangException(ErlangErrorReasons.BadArithmetic);

    private static Term MetadataCommand(Term name, Term metadata)
        => Term.Tuple(
            Term.A(N.SetInfo),
            name,
            metadata,
            TimeMode(N.Local)
        );

    private static Term TimeMode(string mode) => Term.List(Term.Tuple(Term.A(N.Time), Term.A(mode)));

    private async ValueTask<Term> FileDevice(Term command, Term state)
    {
        switch (command)
        {
            case TupleTerm { Items: [Atom { Name: N.FileInfo }, var name] }:
                return await FileValue(name, N.ReadInfo, name);
            case TupleTerm { Items: [Atom { Name: N.FileInfo }, var name, var options] }:
                return await FileValue(
                    name,
                    N.ReadInfo,
                    name,
                    options
                );
            case TupleTerm { Items: [Atom { Name: F.Open }, var name, var options] }:
                if (IsTrue(await Lists(N.Member, Term.A(F.Write), options)))
                {
                    Term ready = await Call(FilelibLibraryNames.Module, N.EnsureDir, name);
                    if (!ready.Equals(Ok)) throw Error(
                        N.Disk,
                        2,
                        2794,
                        Match(ready).Reason
                    );
                }
                var modes = await Bif(N.Append, options, Term.List(Term.A(F.Binary)));

                return Term.Tuple(await FileValue(
                    name,
                    F.Open,
                    name,
                    modes
                ), name);
            case TupleTerm { Items: [Atom { Name: N.List }, var name] }:
                return await FileValue(name, N.List, name);
            case TupleTerm { Items: [Atom { Name: N.SetInfo }, var name, var info] }:
                _ = await FileValue(
                    name,
                    F.WriteInfo,
                    name,
                    info
                );

                return state;
            case TupleTerm { Items: [Atom { Name: N.SetInfo }, var name, var info, var options] }:
                _ = await FileValue(
                    name,
                    F.WriteInfo,
                    name,
                    info,
                    options
                );

                return state;
            case TupleTerm { Items: [Atom { Name: N.EnsurePath }, var directory] }:
                Term created = await Call(FilelibLibraryNames.Module, N.EnsurePath, directory);

                return created is TupleTerm { Items: [Atom { Name: F.Error }, var problem] }
                    ? Term.Tuple(directory, Invocation(N.EnsurePath, [directory]), problem) : Pending(directory);
            case TupleTerm { Items: [Atom { Name: N.Delay }, var callback] }
                when state is MapTerm map && map.TryGet(Term.A(N.Flush), out var previous) && previous != null:
                var fields = map.Entries.ToDictionary();
                fields[Term.A(N.Flush)] = new Cons(callback, previous);

                return new MapTerm(fields);
            case Atom { Name: N.Flush } when state is MapTerm pending
                && pending.TryGet(Term.A(N.Name), out var file) && file != null
                && pending.TryGet(Term.A(N.Flush), out var callbacks) && callbacks != null:
                foreach (Term action in Cons.Items(callbacks))
                    _ = await Apply(action, file);

                return file;
        }
        if (state is not TupleTerm { Items: [var handle, var filename] })
            throw Clause(
                N.Disk,
                2782,
                command,
                state
            );
        switch (command)
        {
            case TupleTerm { Items: [Atom { Name: F.Read }, var count] }:
                return Term.Tuple(await FileValue(
                    filename,
                    F.Read,
                    handle,
                    count
                ), state);
            case TupleTerm { Items: [Atom { Name: F.Pread }, var offset, var count] }:
                return Term.Tuple(await FileValue(
                    filename,
                    F.Pread,
                    handle,
                    offset,
                    count
                ), state);
            case TupleTerm { Items: [Atom { Name: N.Seek or F.Seek } how, var loc, var offset] }:
                var result = await FileValue(
                    filename,
                    F.Seek,
                    handle,
                    Term.Tuple(loc, offset)
                );

                return how.Name == N.Seek ? state : Term.Tuple(result, state);
            case TupleTerm { Items: [Atom { Name: F.Write }, var data] }:
                _ = await FileValue(
                    filename,
                    F.Write,
                    handle,
                    data
                );

                return state;
            case TupleTerm { Items: [Atom { Name: F.Pwrite }, var offset, var data] }:
                _ = await FileValue(
                    filename,
                    F.Pwrite,
                    handle,
                    offset,
                    data
                );

                return state;
            case Atom { Name: F.Close }:
            case TupleTerm { Items: [Atom { Name: F.Close }, var file] } when file.Equals(filename):
                _ = await FileValue(filename, F.Close, handle);

                return Pending(filename);
            default:
                throw Clause(
                    N.Disk,
                    2782,
                    command,
                    state
                );
        }
    }

    private static MapTerm Pending(Term name)
        => new(new Dictionary<Term, Term> { [Term.A(N.Name)] = name, [Term.A(N.Flush)] = Nil.Value });

    private static Term Invocation(string name, Term[] args)
        => Term.Tuple(Term.A(N.File), Term.A(name == N.ReadInfo ? N.FileInfo : name), Cons.From(args));

    private async ValueTask<Term> FileValue(Term filename, string name, params Term[] args)
    {
        Term result = await Call(N.File, name, args);
        if (result is TupleTerm { Items: [Atom { Name: F.Ok }, var value] }) return value;
        if (result is Atom { Name: F.Eof or F.Ok }) return result;
        if (result is not TupleTerm { Items: [Atom { Name: F.Error }, var reason] }) throw Choice(result);
        if (name == F.Seek)
            args[1] = Term.Tuple(Term.Tuple(args[0], filename), Pair(args[1]).Items[1]);
        var call = Invocation(name, args);
        if (name is N.List or F.WriteInfo) throw Throw(Term.Tuple(filename, call, reason));
        if (name == F.Close) throw Throw(Term.Tuple(Term.Tuple(filename, call, reason)));
        throw Throw(Term.Tuple(filename, Term.Tuple(call, reason)));
    }
}
