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
    private sealed record Source(Term Name, Term Path, Term? Parent);

    private async ValueTask<Term> AddPath(
        Reader reader,
        Term name,
        Term input,
        AddSettings settings
    )
    {
        var pending = new Stack<Source>();
        pending.Push(new Source(name, input, null));
        while (pending.TryPop(out var source))
        {
            context.Cancellation.ThrowIfCancellationRequested();
            try
            {
                var result = await AddSource(
                    reader,
                    source,
                    settings,
                    pending
                );
                if (IsError(result)) return result;
            }
            catch (ErlangException failure) when (source.Parent != null
                && failure.ExceptionClass == ErlangExceptionClasses.Throw
                && IsError(failure.Reason))
            {
                var detail = Pair(failure.Reason).Items[1];

                return detail is TupleTerm { Items.Count: 2 } ? failure.Reason : Failure(Term.Tuple(source.Parent, detail));
            }
        }

        return Ok;
    }

    private async ValueTask<Term> AddSource(
        Reader reader,
        Source source,
        AddSettings settings,
        Stack<Source> pending
    )
    {
        var metadata = await File(settings.Dereference ? N.Info : N.LinkInfo, source.Path, PosixTime);
        if (IsError(metadata)) return Failure(Term.Tuple(source.Path, Pair(metadata).Items[1]));
        var info = Result(metadata);
        if (info is not TupleTerm { Items: [Atom { Name: N.FileInfo }, ..], Items.Count: InfoLength } record)
            throw Choice(metadata);
        var attributes = record.Items;
        if (attributes[InfoType] is Atom { Name: N.Directory })
        {
            var result = await File(N.ListDirectory, source.Path);
            if (IsError(result)) return Failure(Term.Tuple(source.Path, Pair(result).Items[1]));
            if (settings.Verbose) _ = await Format(N.Added, source.Name);
            var directory = Result(result);
            if (directory is not Nil)
            {
                foreach (var relative in Cons.Items(directory).Reverse())
                {
                    var fullPath = await Filename(N.Join, source.Path, relative);
                    var target = await Filename(N.Join, source.Name, relative);
                    pending.Push(new Source(target, fullPath, source.Path));
                }

                return Ok;
            }
        }
        else if (settings.Verbose)
            _ = await Format(N.Added, source.Name);

        var header = new Header
        {
            Name = source.Name,
            Mode = Number(settings.Mode ?? attributes[InfoMode]),
            User = Number(settings.User ?? attributes[InfoUser]),
            Group = Number(settings.Group ?? attributes[InfoGroup]),
            Accessed = Number(settings.Accessed ?? attributes[InfoAccessed]),
            Modified = Number(settings.Modified ?? attributes[InfoModified]),
            Created = Number(settings.Created ?? attributes[InfoCreated])
        };
        switch (attributes[InfoType])
        {
            case Atom { Name: N.Regular }:
                header.Size = Number(attributes[InfoSize]);
                header.Type = FileType;
                break;
            case Atom { Name: N.Directory }:
                header.Type = DirectoryType;
                header.Name = await Bif(N.Append, header.Name, Term.String(N.Slash));
                break;
            case Atom { Name: N.Symlink }:
                header.Type = SymlinkType;
                header.Link = Result(await File(N.ReadLink, source.Path));
                break;
            case Atom { Name: N.Device } when (header.Mode & TypeMask) == CharacterMode
                || (header.Mode & TypeMask) == BlockMode:
                header.Type = (header.Mode & TypeMask) == CharacterMode ? CharacterType : BlockType;
                header.Major = Number(attributes[InfoMajor]);
                header.Minor = Number(attributes[InfoMinor]);
                break;
            case Atom { Name: N.Other } when (header.Mode & TypeMask) == FifoMode:
                header.Type = FifoType;
                break;
            default:
                return Failure(Term.Tuple(Term.A(N.InvalidType), source.Name, info));
        }
        var written = await Write(reader, await BuildHeader(header));
        if (header.Type != FileType) return written;
        RequireOk(written);
        var copied = await Copy(reader, source.Path, settings.Chunks);
        if (copied != header.Size)
            throw Match(Term.Tuple(Ok, new Integer(copied), reader.Record()));

        return await Write(reader, new BitString(new byte[Padding(header.Size)]));
    }

    private async ValueTask<BigInteger> Copy(Reader reader, Term source, Term chunks)
    {
        var opened = await File(N.Open, source, Term.List(Term.A(N.Read), Term.A(N.Binary)));
        if (IsError(opened)) throw Throw(opened);
        var descriptor = Result(opened);
        BigInteger total = 0;
        try
        {
            using var frame = Frame(N.Chunked, 4, 2311);
            while (true)
            {
                context.Cancellation.ThrowIfCancellationRequested();
                var read = await File(N.Read, descriptor, chunks);
                if (read is Atom { Name: N.Eof }) return total;
                if (read is not TupleTerm { Items: [Atom { Name: F.Ok }, BitString bytes] })
                    throw Throw(read);
                RequireOk(await Write(reader, bytes));
                total += bytes.ByteLength;
            }
        }
        finally
        {
            _ = await File(N.Close, descriptor);
        }
    }
}
