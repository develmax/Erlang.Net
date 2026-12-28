// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader
{
    private static bool Char(Term value, char ch) => value is Integer n && n.Value == ch;

    private static Term Reverse(Term value, Term? tail = null)
    {
        var result = tail ?? Nil.Value;
        while (value is Cons cell)
        {
            result = new Cons(cell.Head, result);
            value = cell.Tail;
        }
        if (value is not Nil) throw new ErlangException(ErlangErrorReasons.BadArgument);

        return result;
    }

    private static Term Append(Term prefix, Term suffix) => Cons.From(Cons.Items(prefix), suffix);

    private static Term Join(Term folder, Term basename) => Append(folder, new Cons(Term.I('/'), basename));

    private Term Paths(Term paths)
    {
        var result = new List<Term>();
        while (paths is Cons item)
        {
            if (item.Head is Atom atom)
                result.Add(Term.String(atom.Name));
            else if (item.Head is Nil or Cons)
                result.Add(item.Head);
            paths = item.Tail;
        }
        if (paths is not Nil) throw Clause(N.Paths, 1461, paths);

        return Cons.From(result);
    }

    private bool Contains(char ch, Term path)
    {
        var pending = new Stack<Term>();
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (path is Nil)
            {
                if (!pending.TryPop(out path!)) return false;
                continue;
            }
            if (path is not Cons item) throw Clause(
                N.DeepMember,
                1436,
                Term.I(ch),
                path
            );
            if (Char(item.Head, ch)) return true;
            path = item.Tail;
            if (item.Head is Cons or Atom)
            {
                pending.Push(path);
                path = item.Head is Atom atom ? Term.String(atom.Name) : item.Head;
            }
        }
    }

    private async ValueTask<bool> Windows()
        => await Bif(N.SystemInfo, Term.A(N.OsType)) is TupleTerm { Items: [Atom { Name: N.Windows }, _] };

    private async ValueTask<bool> IsBasename(Term file)
    {
        if (Contains('/', file)) return false;
        if (!await Windows()) return true;
        if (file is Cons { Tail: Cons { Head: var part } } && Char(part, ':')) return false;

        return !Contains('\\', file);
    }

    private async ValueTask<Term> SplitName(Term primary, Term path)
    {
        if (path is TupleTerm { Items: [Atom { Name: N.Archive }, _, _] }) return path;
        if (primary is not Atom { Name: N.Undefined })
        {
            path = await Absolute(path);
            var real = await RealPath(path);
            if (Prefix(primary, real, out var tail))
            {
                if (tail is Nil) return Term.Tuple(Term.A(N.Archive), primary, tail);
                if (tail is Cons next && Char(next.Head, '/'))
                    return Term.Tuple(Term.A(N.Archive), primary, next.Tail);
            }
        }

        using var site = Site(N.NameSplit, 2, LocalDirectoryLoaderNames.SplitName);
        var extension = Reverse(await Init(N.ArchiveExtension));
        var rest = path;
        Term previous = Nil.Value;
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (rest is Nil || rest is Cons next && Char(next.Head, '/'))
            {
                if (Prefix(extension, previous, out _))
                {
                    var archive = await Absolute(Reverse(previous));

                    return Term.Tuple(Term.A(N.Archive), archive, rest is Cons slash ? slash.Tail : Nil.Value);
                }
                if (rest is Nil) return Pair(Term.A(PrimZipNames.File), path);
            }
            if (rest is not Cons cell)
                throw Clause(
                    LocalDirectoryLoaderNames.ArchiveSplit,
                    LocalDirectoryLoaderNames.CheckArchive,
                    rest,
                    extension,
                    previous
                );
            previous = new Cons(cell.Head, previous);
            rest = cell.Tail;
        }
    }

    private static bool Prefix(Term prefix, Term value, out Term tail)
    {
        tail = value;
        while (prefix is Cons item)
        {
            if (tail is not Cons next || !item.Head.Equals(next.Head)) return false;
            prefix = item.Tail;
            tail = next.Tail;
        }

        return prefix is Nil;
    }

    private async ValueTask<Term> Absolute(Term path)
    {
        bool windows = await Windows();
        var name = Normalize(path, windows);
        bool slash = name is Cons head && Char(head.Head, '/');
        bool drive = name is Cons { Tail: Cons separator } && Char(separator.Head, ':');
        if (!windows && slash) return name;
        if (windows && (slash && name is Cons { Tail: Cons second } && Char(second.Head, '/')
            || drive && name is Cons { Tail: Cons { Tail: Cons third } } && Char(third.Head, '/'))) return name;

        if (await File(N.GetCwd) is not TupleTerm { Items: [Atom { Name: F.Ok }, var cwd] }) return name;
        if (windows && name is Cons first)
        {
            if (slash)
            {
                if (cwd is not Cons { Head: var letter, Tail: Cons colon } || !Char(colon.Head, ':'))
                    throw Clause(
                        LocalLoaderPathNames.Volume,
                        1609,
                        name,
                        cwd
                    );

                // OTP drops the leading slash here when prepending the current drive.
                return new Cons(letter, new Cons(colon.Head, first.Tail));
            }
            if (drive && first.Tail is Cons suffix)
            {
                if (cwd is Cons { Head: var current, Tail: Cons marker } && current.Equals(first.Head) && Char(marker.Head, ':'))
                    return Join(cwd, suffix.Tail);
                var volume = Term.List(first.Head, suffix.Head);
                if (await File(N.GetCwd, volume) is TupleTerm { Items: [Atom { Name: F.Ok }, var baseName] })
                    return Join(baseName, suffix.Tail);

                return Join(volume, suffix.Tail);
            }
        }

        return Join(cwd, name);
    }

    private Term Normalize(Term path, bool windows)
    {
        Term reversed = Nil.Value;
        var pending = new Stack<Term>();
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (path is Nil)
            {
                if (!pending.TryPop(out path!)) return Reverse(reversed);
                continue;
            }
            if (path is not Cons item) throw Choice(path);
            path = item.Tail;
            if (item.Head is Cons or Nil or Atom)
            {
                pending.Push(path);
                path = item.Head is Atom atom ? Term.String(atom.Name) : item.Head;
                continue;
            }
            var value = windows && Char(item.Head, '\\') ? Term.I('/') : item.Head;
            reversed = new Cons(value, reversed);
        }
    }
}
