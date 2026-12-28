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
    private async ValueTask<Term> SafePath(Term path, ReadSettings settings)
    {
        while (path is Cons segment && segment.Head.Equals(Term.I('/'))) path = segment.Tail;
        var safe = await Call(
            FilelibLibraryNames.Module,
            N.SafeRelative,
            path,
            settings.Cwd
        );
        if (safe is Atom { Name: N.Unsafe }) throw Throw(Failure(Term.Tuple(path, Term.A(N.UnsafePath))));

        return await Filename(N.Absname, safe, settings.Cwd);
    }

    private async ValueTask<Term> SafeTarget(Header header, ReadSettings settings)
    {
        var parent = await Filename(N.Dirname, header.Name);
        var resolved = await Filename(N.Join, parent, header.Link);
        var safe = await Call(
            FilelibLibraryNames.Module,
            N.SafeRelative,
            resolved,
            settings.Cwd
        );
        if (safe is Atom { Name: N.Unsafe }) throw Throw(Failure(Term.Tuple(header.Link, Term.A(N.UnsafeSymlink))));

        return header.Link;
    }

    private async ValueTask ExtractFile(Member member, ReadSettings settings)
    {
        var header = member.Header;
        if (header.Kind == N.Regular)
        {
            var name = await SafePath(header.Name, settings);
            using var frame = Frame(N.ExtractFile, 3, 466);
            if (await CanWrite(name, settings))
                await StreamFile(name, member, settings);
            else
                await Skip(member);
            if (settings.Verbose) _ = await Format(N.Extracted, header.Name);
            _ = await SetInformation(name, header);

            return;
        }

        await Skip(member);
        var path = await SafePath(header.Name, settings);
        switch (header.Kind)
        {
            case N.Directory:
                if (settings.Verbose) _ = await Format(N.Extracted, header.Name);
                if (!await MakeDirectory(path)) return;
                break;
            case N.Symlink:
                if (settings.Verbose) _ = await Format(N.Extracted, header.Name);
                await MakeSymlink(path, await SafeTarget(header, settings), settings);

                return;
            case N.Char or N.Block or N.Fifo:
                bool write = await CanWrite(path, settings);
                if (write) await WriteEmpty(path);
                if (settings.Verbose) _ = await Format(write ? N.Extracted : N.Existing, header.Name);
                if (!write) return;
                break;
            default:
                if (settings.Verbose) _ = await Format(N.Ignored, header.Name, Term.A(header.Kind));

                return;
        }
        _ = await SetInformation(path, header);
    }

    private async ValueTask<bool> CanWrite(Term path, ReadSettings settings)
        => !settings.Keep || await File(N.Info, path) is not TupleTerm { Items: [Atom { Name: F.Ok }, _] };

    private ValueTask<Term> EnsureDirectory(Term path) => Call(FilelibLibraryNames.Module, N.EnsureDir, path);

    private async ValueTask StreamFile(Term path, Member member, ReadSettings settings)
    {
        var modes = Term.List(Term.A(N.Write), Term.A(N.Raw), Term.A(N.Binary));
        var opened = await File(N.Open, path, modes);
        if (Missing(opened))
        {
            using var frame = Frame(N.OpenOutput, 1, 512);
            RequireOk(await EnsureDirectory(path));
            opened = await File(N.Open, path, modes);
        }
        if (IsError(opened)) throw Throw(opened);

        var destination = Result(opened);
        try
        {
            using var frame = Frame(N.StreamToFile, 3, 523);
            while (!member.Remaining.IsZero)
            {
                context.Cancellation.ThrowIfCancellationRequested();
                var read = await MemberRead(member, Number(settings.Chunks));
                if (IsError(read)) throw Throw(read);
                if (read is not TupleTerm { Items: [Atom { Name: F.Ok }, BitString data] }) throw Choice(read);
                var write = await File(N.Write, destination, data);
                if (IsError(write)) throw Throw(write);
                if (write is not Atom { Name: F.Ok }) throw Choice(write);
            }
        }
        finally
        {
            _ = await File(N.Close, destination);
        }
    }

    private static bool Missing(Term result)
        => result is TupleTerm { Items: [Atom { Name: F.Error }, Atom { Name: N.Missing }] };

    private async ValueTask<bool> MakeDirectory(Term path)
    {
        var result = await File(N.MakeDirectory, path);
        if (Missing(result)) result = await EnsureDirectory(await Filename(N.Join, path, Term.String(N.Wildcard)));

        return result switch
        {
            Atom { Name: F.Ok } => true,
            TupleTerm { Items: [Atom { Name: F.Error }, Atom { Name: N.NotSupported or N.Exists }] } => false,
            _ => throw Throw(result)
        };
    }

    private async ValueTask MakeSymlink(Term path, Term target, ReadSettings settings)
    {
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var result = await File(N.MakeSymlink, target, path);
            if (result is Atom { Name: F.Ok } or TupleTerm { Items: [Atom { Name: F.Error }, Atom { Name: N.Exists }] })
                return;
            if (result is TupleTerm { Items: [Atom { Name: F.Error }, Atom { Name: N.NotSupported }] })
            {
                if (settings.Verbose) _ = await Format(N.UnsupportedSymlink, path);

                return;
            }
            if (!Missing(result)) throw Throw(result);
            RequireOk(await EnsureDirectory(path));
        }
    }

    private async ValueTask WriteEmpty(Term path)
    {
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var result = await File(F.WriteFile, path, new BitString([]));
            if (result is Atom { Name: F.Ok }) return;
            if (!Missing(result)) throw Throw(result);
            var created = await EnsureDirectory(path);
            if (IsError(created)) throw Throw(created);
        }
    }

    private static Term PosixTime => Term.List(Term.Tuple(Term.A(N.Time), Term.A(N.Posix)));

    private ValueTask<Term> SetInformation(Term name, Header header)
    {
        var metadata = Enumerable.Repeat<Term>(Term.A(N.Undefined), InfoLength).ToArray();
        metadata[0] = Term.A(N.FileInfo);
        metadata[InfoMode] = new Integer(header.Mode);
        metadata[InfoModified] = new Integer(header.Modified);
        if (header.Type is CharacterType or BlockType)
        {
            metadata[InfoMajor] = new Integer(header.Major);
            metadata[InfoMinor] = new Integer(header.Minor);

            return File(F.WriteInfo, name, Term.Tuple(metadata));
        }

        return File(
            F.WriteInfo,
            name,
            Term.Tuple(metadata),
            PosixTime
        );
    }
}
