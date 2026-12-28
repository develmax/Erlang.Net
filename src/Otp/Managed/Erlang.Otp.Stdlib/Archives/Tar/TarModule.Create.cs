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
    private async ValueTask<Term> Create(
        Term name,
        Term files,
        Term options,
        int arity
    )
    {
        if (name is not (Cons or Nil or BitString { IsBinary: true }))
            throw arity == 2 ? Clause(
                N.Create,
                854,
                name,
                files
            ) : Clause(
                N.Create,
                883,
                name,
                files,
                options
            );

        var modes = new List<Term> { Term.A(N.Write) };
        foreach (var option in Cons.Items(options))
            if (option is Atom { Name: N.Compressed or N.Cooked }) modes.Add(option);

        var opened = await Open(name, Cons.From(modes));
        if (IsError(opened)) return opened;
        var archive = Result(opened);
        while (files is Cons next)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var value = next.Head;
            var result = value is TupleTerm { Items: [var target, var source] }
                ? await Add([archive, source, target, options])
                : await Add([archive, value, value, options]);
            if (IsError(result))
            {
                _ = await Close(archive);

                return result;
            }
            files = next.Tail;
        }
        if (files is not Nil) throw Clause(
            N.DoCreate,
            893,
            archive,
            files,
            options
        );

        return await Close(archive);
    }

    private async ValueTask<Term> Add(IReadOnlyList<Term> args)
    {
        var archive = args[0];
        var options = args[^1];
        Term input;
        Term name;
        if (args.Count == 3)
        {
            if (args[1] is TupleTerm { Items: [Cons or Nil, Cons or Nil or BitString { IsBinary: true }] } pair)
            {
                name = pair.Items[0];
                input = pair.Items[1];
            }
            else if (args[1] is Cons or Nil)
                name = input = args[1];
            else
                throw Clause(
                    N.Add,
                    924,
                    archive,
                    args[1],
                    options
                );
        }
        else
        {
            input = args[1];
            name = args[2];
            if (input is not (Cons or Nil) && (input is not BitString { IsBinary: true }
                || name is not (Cons or Nil) || options is not (Cons or Nil)))
                throw Clause(
                    N.Add,
                    976,
                    archive,
                    input,
                    name,
                    options
                );
        }

        var reader = Reader.From(archive);
        if (reader is { Access: Atom { Name: N.Read } }) return Failure(Term.A(N.AccessError));
        if (reader is not { Access: Atom { Name: N.Write } } || name is not (Cons or Nil) || options is not (Cons or Nil))
            return Failure(Term.Tuple(Term.A(N.BadArg), archive));
        var settings = AddSettings.Parse(options);

        return input is BitString bytes ? await AddBinary(
            reader,
            name,
            bytes,
            settings
        )
            : await AddPath(
                reader,
                name,
                input,
                settings
            );
    }

    private sealed class AddSettings
    {
        internal bool Dereference { get; private set; }
        internal bool Verbose { get; private set; }
        internal Term Chunks { get; private set; } = Term.I(ChunkSize);
        internal Term? Mode { get; private set; }
        internal Term? Modified { get; private set; }
        internal Term? Accessed { get; private set; }
        internal Term? Created { get; private set; }
        internal Term? User { get; private set; }
        internal Term? Group { get; private set; }

        internal static AddSettings Parse(Term options)
        {
            var result = new AddSettings();
            foreach (var option in Cons.Items(options))
            {
                switch (option)
                {
                    case Atom { Name: N.Verbose }:
                        result.Verbose = true;
                        break;
                    case Atom { Name: N.Deref }:
                        result.Dereference = true;
                        break;
                    case TupleTerm { Items: [Atom key, var value] }:
                        switch (key.Name)
                        {
                            case N.Chunk: result.Chunks = value; break;
                            case N.Mode: result.Mode = value; break;
                            case N.Uid: result.User = value; break;
                            case N.Gid: result.Group = value; break;
                            case N.Mtime: result.Modified = value; break;
                            case N.Atime: result.Accessed = value; break;
                            case N.Ctime: result.Created = value; break;
                        }
                        break;
                }
            }

            return result;
        }
    }

    private static BigInteger AddTime(Term? value, Term now)
        => Number(value is null or Atom { Name: N.Undefined } ? now : value);

    private async ValueTask<Term> AddBinary(
        Reader reader,
        Term name,
        BitString bytes,
        AddSettings settings
    )
    {
        if (settings.Verbose) _ = await Format(N.Added, name);
        var now = await Call(OsNativeNames.Module, N.SystemTime, Term.A(N.Seconds));
        var header = new Header
        {
            Name = name,
            Size = bytes.ByteLength,
            Type = FileType,
            Accessed = AddTime(settings.Accessed, now),
            Modified = AddTime(settings.Modified, now),
            Created = AddTime(settings.Created, now),
            Mode = Number(settings.Mode ?? Term.I(DefaultMode)),
            User = Number(settings.User ?? Term.I(0)),
            Group = Number(settings.Group ?? Term.I(0))
        };
        using var frame = Frame(N.AddOne, 4, 1087);
        RequireOk(await Write(reader, await BuildHeader(header)));
        var result = await Write(reader, Term.List(bytes, new BitString(new byte[Padding(bytes.ByteLength)])));

        return result is TupleTerm { Items: [Atom { Name: F.Error }, var reason] }
            ? Failure(Term.Tuple(name, reason))
            : result;
    }
}
