// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader
{
    internal async ValueTask<Term> Callback(string name, IReadOnlyList<Term> env, IReadOnlyList<Term> args)
    {
        switch (name)
        {
            case N.Main:
                return await Server((Pid)env[0]);
            case N.Parallel:
                return await Launch(env);
            case N.Worker:
                return await Worker(env);
            case N.VirtualInfo:
                return env[0];
            case N.VirtualContents:
                return new BitString(Array.Empty<byte>());
            case N.Open:
                return await OpenMember(
                    env[0],
                    env[1],
                    args[0],
                    args[1]
                );
            case N.Fold:
                var visited = await Apply(env[0], args[0], args[1]);
                if (visited is not TupleTerm { Items: [var more, var next] }) throw Bad(visited);

                return Term.Tuple(more, Yes, next);
        }

        if (args[0] is not TupleTerm { Items: [var components, var info, var bin] })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        var acc = args[1];
        switch (name)
        {
            case N.Read:
                if (components.Equals(env[0])) return Pair(No, Success(await Apply(bin)));
                break;
            case N.Info:
                if (components.Equals(env[0]) || components is Cons { Head: Nil } part && part.Tail.Equals(env[0]))
                    return Pair(No, Success(await Apply(info)));
                break;
            case N.List:
                return Pair(Yes, ListMember(components, env[0], acc));
            case N.Ebins:
                if (components is Cons { Head: Nil, Tail: Cons { Head: var folder, Tail: Cons { Head: var app, Tail: Nil } } }
                    && folder.Equals(Term.String(N.ReverseEbin)))
                    return Pair(Yes, new Cons(Reverse(app, Term.String(N.BinaryDirs)), acc));
                break;
            default:
                throw new InvalidOperationException(name);
        }

        return Pair(Yes, acc);
    }

    private static Term ListMember(Term components, Term request, Term acc)
    {
        if (components is not Cons item || acc is not TupleTerm { Items: [var status, var names] }) return acc;
        if (item.Tail.Equals(request))
            return item.Head is Nil ? Success(names) : Pair(status, new Cons(Reverse(item.Head), names));
        if (item is { Head: Nil, Tail: Cons sub } && sub.Tail.Equals(request))
            return Pair(status, new Cons(Reverse(sub.Head), names));
        if (request is Cons { Head: Nil, Tail: Nil })
        {
            if (item.Tail is Nil) return Success(new Cons(Reverse(item.Head), names));
            if (item is { Head: Nil, Tail: Cons { Head: var child, Tail: Nil } })
                return Success(new Cons(Reverse(child), names));
        }

        return acc;
    }

    private async ValueTask<Term> OpenMember(
        Term visitor,
        Term fakeInfo,
        Term member,
        Term state
    )
    {
        if (member is not TupleTerm { Items: [var name, var getInfo, var getBin] }
            || state is not TupleTerm { Items: [var acc, var metadata, var directories] })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);

        var parts = Components(name);
        if (parts is Cons { Head: Nil } folder) directories = new Cons(folder.Tail, directories);
        var virtuals = new Stack<TupleTerm>();
        Term includes = Term.List(Pair(Yes, parts));
        var current = parts;
        while (current is Cons { Tail: Cons path })
        {
            context.Cancellation.ThrowIfCancellationRequested();
            current = path;
            if (Cons.Items(directories).Contains(path)) continue;
            var info = Closures.Bind(N.VirtualInfo, fakeInfo);
            var bin = Closures.Bind(N.VirtualContents);
            var entry = new Cons(Nil.Value, path);
            virtuals.Push(Term.Tuple(entry, info, bin));
            includes = new Cons(Term.Tuple(
                Yes,
                entry,
                info,
                bin
            ), includes);
            directories = new Cons(path, directories);
        }

        // Opening populates the entire cache. Only a later fold can stop at
        // the first matching entry. A duplicate name makes this observable.
        async ValueTask<Term> Next(Term entry, Term value)
        {
            var response = await Apply(visitor, entry, value);

            return response is TupleTerm { Items: [_, var next] } ? next : throw Bad(response);
        }

        while (virtuals.TryPop(out var entry)) acc = await Next(entry, acc);
        acc = await Next(Term.Tuple(parts, getInfo, getBin), acc);

        return Term.Tuple(Yes, includes, Term.Tuple(acc, metadata, directories));
    }
}
