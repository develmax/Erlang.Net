// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilelibNames;
using N = Erlang.FilenameNames;
using F = Erlang.FilelibFrames;

namespace Erlang;

internal sealed partial class FilelibModule
{
    private async ValueTask<List<Term>> Traverse(Term body, string backend)
    {
        if (body is TupleTerm { Items: [Atom { Name: Literal }, var file] })
        {
            using var literal = F.LiteralFile.Enter(context);

            return await Exists(file, backend) ? [file] : [];
        }

        // Carry the double-star visit separately from its post-order match. This
        // also keeps recursive walks and long patterns off the CLR call stack.
        using var site = F.WildNext.Enter(context);
        var result = new List<Term>();
        var pending = new Stack<(Term Path, Term Patterns, Term? Child, bool AfterChildren)>();
        var root = (Cons)body;
        pending.Push((root.Head, root.Tail, null, false));
        while (pending.TryPop(out var visit))
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var (path, patterns, child, afterChildren) = visit;
            if (patterns is not Cons part)
            {
                result.Add(path);
                continue;
            }
            if (afterChildren)
            {
                if (await Match(part.Head, child!))
                    pending.Push((path, part.Tail, null, false));
                continue;
            }
            bool recursive = part.Head is Cons { Head: Atom { Name: DoubleStar }, Tail: Nil };
            if (recursive && child is not null)
                pending.Push((path, part.Tail, child, true));
            if (part.Head.Equals(Term.String(ParentDir)))
            {
                if (Yes(await Inspect(IsDir, path, backend)))
                    pending.Push((await Name(N.Join, path, part.Head), part.Tail, null, false));
                continue;
            }

            Term listing;
            using ((recursive ? F.DoubleChildren : F.WildChildren).Enter(context))
                listing = await Eval(backend, ListDir, path);
            if (listing is not TupleTerm { Items: [Atom { Name: N.Ok }, var files] })
                continue;
            var prefix = recursive ? Nil.Value : await PrepareBase(path);
            foreach (var name in Cons.Items(files).Reverse())
            {
                if (recursive)
                    pending.Push((await Name(N.Join, path, name), patterns, name, false));
                else if (await Match(part.Head, name))
                    pending.Push((Append(prefix, name), part.Tail, null, false));
            }
        }

        return result;
    }

    private async ValueTask<bool> Exists(Term path, string backend)
    {
        Term response;
        using (F.LiteralInfo.Enter(context))
            response = await Eval(backend, ReadLinkInfo, path);
        if (response is TupleTerm { Items: [Atom { Name: N.Error }, _] })
            return false;
        if (!Success(response))
            throw F.LiteralInfo.Case(context, response);
        if (await Call(OsNativeNames.Module, OsNativeNames.Type) is not TupleTerm { Items: [Atom { Name: N.Win32 }, _] })
            return true;

        // Windows file APIs normalize ".." before access. OTP additionally checks
        // that each segment immediately before a parent reference is a directory.
        var parts = await Name(N.Split, path);
        var prefix = new List<Term>();
        while (parts is Cons current)
        {
            parts = current.Tail;
            if (parts is Cons next && next.Head.Equals(Term.String(ParentDir)))
            {
                var candidate = prefix.Count == 0 ? current.Head : await Name(N.Join, Cons.From(prefix.Append(current.Head)));
                var metadata = await Eval(backend, ReadLinkInfo, candidate);
                if (metadata is not TupleTerm { Items: [Atom { Name: N.Ok }, TupleTerm { Items.Count: InfoArity } info] }
                    || info.Items[0] is not Atom { Name: Record } || info.Items[InfoType] is not Atom { Name: DirectoryType })
                    return false;
                parts = next.Tail;
            }
            else
                prefix.Add(current.Head);
        }

        return true;
    }
}
