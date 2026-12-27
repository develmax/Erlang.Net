// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilenameNames;
using L = Erlang.FilenameLines;

namespace Erlang;

internal sealed partial class FilenameModule
{
    private async ValueTask<Atom> PathType(Term name)
    {
        if (name is Atom atom)
            name = Term.String(atom.Name);
        if (name is BitString { IsBinary: true } bytes)
            name = Chars(bytes);
        if (!IsList(name))
            throw Clause(Pathtype, L.PathClause, name);

        // Only the prefix is inspected. Ignored suffixes can be improper.
        while (name is Cons first)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (first.Head is Cons or Nil or Atom)
            {
                name = await Expand(
                    first.Head,
                    first.Tail,
                    windows ? WinPath : UnixPath,
                    1,
                    windows ? L.WinFirst : L.UnixInline
                );
                continue;
            }
            if (!windows)
                return A(Is(first.Head, '/') ? Absolute : Relative);

            if (first.Tail is Cons second)
            {
                if (IsList(second.Head))
                {
                    name = new Cons(first.Head, await Expand(
                        second.Head,
                        second.Tail,
                        WinPath,
                        1,
                        L.WinSecond
                    ));
                    continue;
                }
                if (Separator(first.Head))
                    return A(Separator(second.Head) ? Absolute : VolumeRelative);
                if (second.Tail is Cons third && IsList(third.Head))
                {
                    name = new Cons(first.Head, new Cons(second.Head,
                        await Expand(
                            third.Head,
                            third.Tail,
                            WinPath,
                            1,
                            L.WinThird
                        )));
                    continue;
                }
                if (Is(second.Head, ':'))
                    return A(second.Tail is Cons after && Separator(after.Head) ? Absolute : VolumeRelative);
            }

            return A(Separator(first.Head) ? VolumeRelative : Relative);
        }

        return A(Relative);
    }

    private Term Components(Term value)
    {
        bool binary = IsBinary(value);
        Term rest = binary ? Chars((BitString)value) : FlatAt(
            value,
            Split,
            1,
            L.SplitFlatten
        );
        var parts = new List<Term>();
        var slash = Term.I('/');
        if (windows && rest is Cons { Head: var left, Tail: Cons second }
            && Separator(left) && Separator(second.Head) && (!binary || left.Equals(second.Head)))
        {
            parts.Add(Output([slash, slash], binary));
            rest = second.Tail;
            if (!binary && rest is Cons right && Separator(right.Head))
            {
                parts.Add(Term.List(slash));
                rest = right.Tail;
            }
        }
        else if (windows && rest is Cons { Head: var drive, Tail: Cons colon }
            && Is(colon.Head, ':') && (!binary || IsLetter(drive)))
        {
            // win32_split/1 rewrites leading backslashes before matching the
            // list drive clause. That clause accepts non-letter prefixes.
            var prefix = new List<Term> { Is(drive, '\\') ? slash : Lower(drive), colon.Head };
            rest = colon.Tail;
            if (rest is Cons end && Separator(end.Head))
            {
                prefix.Add(slash);
                rest = end.Tail;
            }
            parts.Add(Output(prefix, binary));
        }
        else if (rest is Cons root && Separator(root.Head))
        {
            parts.Add(Output([slash], binary));
            rest = root.Tail;
        }

        var part = new List<Term>();
        while (rest is Cons cell)
        {
            if (Separator(cell.Head))
            {
                if (part.Count != 0)
                    parts.Add(Output(part, binary));
                part.Clear();
            }
            else if (cell.Head is Integer)
                part.Add(cell.Head);
            else
                throw Clause(
                    Split,
                    L.SplitClause,
                    rest,
                    Rev(part),
                    Rev(parts),
                    Platform
                );
            rest = cell.Tail;
        }

        if (part.Count != 0)
            parts.Add(Output(part, binary));

        return Cons.From(parts);
    }

    private async ValueTask<Term> AbsoluteFromCwd(Term name)
    {
        Term response;
        using (Site(Absname, 1, L.Cwd))
            response = await Call(FileNameEncodingNames.Module, CurrentDirectory);
        if (response is not TupleTerm { Items: [Atom { Name: Ok }, var directory] })
            throw At(
                Term.Tuple(A(BadMatch), response),
                Absname,
                Term.I(1),
                L.Cwd
            );

        return await AbsoluteFrom(name, directory);
    }

    private async ValueTask<Term> AbsoluteFrom(Term name, Term directory)
    {
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (IsBinary(name) && IsList(directory))
                directory = await Encode(directory, Absname, L.AbsnameBaseBytes);
            if (IsList(name) && IsBinary(directory))
                name = await Encode(name, Absname, L.AbsnamePathBytes);
            Atom kind;
            using (Site(Absname, 2, L.AbsnameType))
                kind = await PathType(name);
            if (kind.Name == Relative)
                return await JoinAbsolute(directory, name);
            if (kind.Name == Absolute)
                return await JoinAll(Term.List(FlatAt(
                    name,
                    Absname,
                    2,
                    L.AbsolutePath
                )));

            Term parts;
            Term baseParts;
            using (Site(Absname, 2, L.Volume))
            {
                parts = Components(name);
                baseParts = Components(directory);
            }

            if (parts is not Cons path)
                throw Clause(
                    AbsnameVr,
                    L.VolumeClause,
                    parts,
                    baseParts,
                    directory
                );
            bool binary = IsBinary(path.Head);
            var prefix = binary ? Chars((BitString)path.Head) : path.Head;
            if (prefix is Cons { Head: var slash, Tail: Nil } && Is(slash, '/') && baseParts is Cons first)
                return await JoinAll(new Cons(first.Head, path.Tail));
            if (prefix is not Cons { Head: var drive, Tail: Cons { Head: var colon, Tail: Nil } } || !Is(colon, ':'))
                throw Clause(
                    AbsnameVr,
                    L.VolumeClause,
                    parts,
                    baseParts,
                    directory
                );

            bool same = false;
            if (baseParts is Cons volume && IsBinary(volume.Head) == binary)
            {
                var component = binary ? Chars((BitString)volume.Head) : volume.Head;
                same = component is Cons start && start.Head.Equals(drive);
            }
            if (!same)
            {
                Term answer;
                using (Site(AbsnameVr, 3, binary ? L.VolumeBinaryDirectory : L.VolumeDirectory))
                    answer = await Call(FileNameEncodingNames.Module, CurrentDirectory, Term.List(drive, colon));
                if (answer is TupleTerm { Items: [Atom { Name: Ok }, var cwd] })
                    directory = binary ? await Encode(cwd, AbsnameVr, L.VolumeBinaryDirectory) : cwd;
                else
                    directory = Output([drive, colon, Term.I('/')], binary);
            }
            int line = same
                ? binary ? L.VolumeBinaryRelative : L.VolumeRelative
                : binary ? L.VolumeBinaryFallback : L.VolumeFallback;
            using (Site(AbsnameVr, 3, line))
                name = await JoinAll(path.Tail);
        }
    }

    private ValueTask<Term> JoinAbsolute(Term directory, Term name)
        => JoinPair(directory, FlatAt(
            name,
            AbsnameJoin,
            2,
            L.JoinAbsolute
        ));
}
