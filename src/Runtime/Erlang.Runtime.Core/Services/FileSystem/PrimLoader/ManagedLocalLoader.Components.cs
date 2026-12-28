// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader
{
    // The list of components and the characters in each component are both
    // reversed in the OTP cache. Empty components denote slashes at either end.
    private Term Components(Term name)
    {
        Term parts = Nil.Value;
        Term reversed = Nil.Value;
        while (name is Cons cell)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (Char(cell.Head, '/'))
            {
                parts = new Cons(reversed, parts);
                reversed = Nil.Value;
            }
            else reversed = new Cons(cell.Head, reversed);
            name = cell.Tail;
        }
        if (name is not Nil) throw Clause(
            N.SplitPath,
            1487,
            name,
            reversed,
            parts
        );

        return new Cons(reversed, parts);
    }

    private static Term Combine(Term paths)
    {
        Term output = Nil.Value;
        while (paths is Cons part)
        {
            if (part.Tail is Nil) return part.Head is Nil ? output : Reverse(part.Head, output);
            output = new Cons(Term.I('/'), Reverse(part.Head, output));
            paths = part.Tail;
        }

        return output;
    }

    private async ValueTask<Term> RealPath(Term name)
    {
        var remaining = Reverse(Components(name));
        var seen = new HashSet<Term>();
        var parent = Term.String(N.Parent);
        var current = Term.String(N.Current);
        Term acc = Nil.Value;
        while (remaining is Cons cell)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            remaining = cell.Tail;
            if (cell.Head.Equals(current)) continue;
            if (cell.Head.Equals(parent) && acc is Cons previous)
            {
                if (previous is { Head: Nil, Tail: Nil }) continue;
                if (!previous.Head.Equals(parent))
                {
                    acc = previous.Tail;
                    continue;
                }
            }

            var next = new Cons(cell.Head, acc);
            var path = Combine(next);
            if (seen.Contains(path)) return name;
            if (await File(N.ReadLink, path) is TupleTerm { Items: [Atom { Name: F.Ok }, var link] })
            {
                seen.Add(path);
                var linked = Reverse(Components(link));
                if (linked is Cons { Head: Nil } || await Windows()) acc = Nil.Value;
                remaining = Append(linked, remaining);
            }
            else acc = next;
        }

        return Combine(acc);
    }
}
