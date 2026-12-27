// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilenameNames;
using L = Erlang.FilenameLines;

namespace Erlang;

internal sealed partial class FilenameModule
{
    private async ValueTask<Term> JoinAll(Term input)
    {
        while (input is Cons { Head: var first, Tail: Cons next })
        {
            context.Cancellation.ThrowIfCancellationRequested();
            using var caller = Site(Join, 1, L.JoinPair);
            input = new Cons(await JoinPair(first, next.Head), next.Tail);
        }
        if (input is not Cons { Head: var name, Tail: Nil })
            throw Clause(Join, L.JoinClause, input);
        if (name is Atom atom)
            name = Term.String(atom.Name);
        if (!IsList(name) && !IsBinary(name))
            throw Clause(Join, L.JoinClause, input);

        return await Normalize(name, Nil.Value);
    }

    private async ValueTask<Term> JoinPair(Term first, Term second)
    {
        if (first is Atom left)
            first = Term.String(left.Name);
        if (second is Atom right)
            second = Term.String(right.Name);
        if (IsBinary(first) && IsList(second))
            second = await Encode(second, Join, L.JoinSecondBytes);
        if (IsList(first) && IsBinary(second))
            first = await Encode(first, Join, L.JoinFirstBytes);
        if (!(IsList(first) && IsList(second) || IsBinary(first) && IsBinary(second)))
            throw Clause(
                Join,
                L.JoinTwoClause,
                first,
                second
            );

        var kind = await PathType(second);

        return kind.Name == Relative ? await Normalize(first, second) : await Normalize(second, Nil.Value);
    }

    private async ValueTask<Term> Expand(
        Term head,
        Term rest,
        string caller,
        int arity,
        int line
    )
    {
        if (head is Atom atom)
            head = Term.String(atom.Name);
        if (head is Nil)
            return rest;
        using var site = Site(caller, arity, line);

        return await Call(
            ErlangModuleNames.Module,
            PlusPlus,
            head,
            rest
        );
    }

    private async ValueTask<Term> Normalize(Term name, Term relative)
    {
        bool binary = IsBinary(name);
        var result = new List<Term>();
        var slash = Term.I('/');
        if (binary)
        {
            name = Chars((BitString)name);
            if (relative is BitString rest)
                relative = Chars(rest);
        }

        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (name is Nil)
            {
                if (relative is Nil)
                    break;
                if (result.Count >= 2 && Is(result[^1], '.') && Is(result[^2], '/'))
                    result.RemoveAt(result.Count - 1);
                else if (result.Count == 0 || !(Is(result[^1], '/') || windows && Is(result[^1], ':')))
                    result.Add(slash);
                name = relative;
                relative = Nil.Value;
                continue;
            }
            if (name is not Cons cell)
                throw Clause(
                    Join1,
                    L.JoinListClause,
                    name,
                    relative,
                    Rev(result),
                    Platform
                );

            Term current = cell.Head;
            if (current is Cons or Nil or Atom)
            {
                name = await Expand(
                    current,
                    cell.Tail,
                    Join1,
                    4,
                    L.JoinListConcat
                );
                continue;
            }
            if (current is not Integer)
                throw Clause(
                    Join1,
                    L.JoinListClause,
                    name,
                    relative,
                    Rev(result),
                    Platform
                );

            if (windows && result.Count == 0 && cell.Tail is Cons second)
            {
                if (IsUpper(current) && Is(second.Head, ':'))
                {
                    result.Add(Lower(current));
                    result.Add(second.Head);
                    name = second.Tail;
                    continue;
                }
                if (Separator(current) && (Is(second.Head, '/') || Is(current, '\\') && Is(second.Head, '\\')))
                {
                    result.Add(slash);
                    result.Add(slash);
                    name = second.Tail;
                    continue;
                }
            }
            if (Separator(current))
            {
                if (result.Count >= 2 && Is(result[^1], '.') && Is(result[^2], '/'))
                    result.RemoveAt(result.Count - 1);
                else if (result.Count == 0 || !Is(result[^1], '/'))
                    result.Add(slash);
            }
            else
                result.Add(current);
            name = cell.Tail;
        }

        bool driveRoot = windows && result.Count == 3 && Is(result[1], ':');
        bool networkRoot = windows && result.Count == 2 && Is(result[0], '/');
        if (result.Count > 1 && Is(result[^1], '/') && !driveRoot && !networkRoot)
            result.RemoveAt(result.Count - 1);

        return Output(result, binary);
    }

    private async ValueTask<Term> AppendPair(Term directory, Term name)
    {
        if (IsBinary(directory) && !IsBinary(name))
            name = await Encode(name, Append, L.AppendSecond);
        if (!IsBinary(directory) && IsBinary(name))
            directory = await Encode(directory, Append, L.AppendFirst);
        if (directory is BitString left && name is BitString right && left.IsBinary && right.IsBinary)
            return new BitString([.. left.ToArray(), (byte)'/', .. right.ToArray()]);

        using var site = Site(Append, 2, L.AppendList);

        return await Call(
            ErlangModuleNames.Module,
            PlusPlus,
            directory,
            new Cons(Term.I('/'), name)
        );
    }

    private async ValueTask<Term> Native(Term input)
    {
        Term normalized;
        using (Site(Nativename, 1, L.NativeJoin))
            normalized = await JoinAll(Term.List(input));
        if (!windows)
            return normalized;
        if (IsBinary(normalized))
            return await Call(
                BinaryModuleNames.Module,
                Replace,
                normalized,
                new BitString("/"u8),
                new BitString("\\"u8),
                Term.List(A(Global))
            );

        return Cons.From(Cons.Items(normalized).Select(item => Is(item, '/') ? Term.I('\\') : item));
    }
}
