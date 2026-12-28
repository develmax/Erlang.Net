// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using API = Erlang.ApplicationApi;
using E = Erlang.RuntimeEtsFacetNames;
using L = Erlang.ListModuleNames;
using N = Erlang.ApplicationEnvironmentNames;
using P = Erlang.ApplicationProtocol;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ApplicationEnvironmentController
{
    private async ValueTask<Term> WriteEnvironment(string function, IReadOnlyList<Term> args)
    {
        if (function == API.SetEnv && args.Count == 2)
        {
            var checkedConfig = await CheckConfiguration(args[0]);
            if (!checkedConfig.Equals(Ok)) return checkedConfig;
            var deadline = await Property(P.Timeout, args[1], I(N.TimeoutMilliseconds));

            return await Request(T(A(function), args[0], args[1]), deadline);
        }
        bool remove = function == API.UnsetEnv;
        bool hasOptions = args.Count == (remove ? 3 : 4);
        var options = hasOptions ? args[^1] : Empty;
        var timeout = hasOptions ? await Property(P.Timeout, options, I(N.TimeoutMilliseconds)) : null;
        var request = remove
            ? T(
                A(function),
                args[0],
                args[1],
                options
            )
            : T(
                A(function),
                args[0],
                args[1],
                args[2],
                options
            );

        return await Request(request, timeout);
    }

    private async ValueTask<bool> IsPersistent(Term options)
    {
        var value = await Property(N.Persistent, options, False);

        return value switch
        {
            Atom { Name: P.True } => true,
            Atom { Name: P.False } => false,
            _ => throw Choice(value)
        };
    }

    private async ValueTask AddEnvironment(Term name, Term pairs)
    {
        foreach (var item in Cons.Items(pairs))
        {
            var (key, value) = Pair(item);
            _ = await Table(E.Insert, T(EnvironmentKey(name, key), value));
        }
    }

    private async ValueTask<Term> UpdateEnvironment(
        Term config,
        Term name,
        Term key,
        Term? value,
        Term options
    )
    {
        if (value == null)
            _ = await Table(E.Delete, EnvironmentKey(name, key));
        else
            _ = await Table(E.Insert, T(EnvironmentKey(name, key), value));
        if (!await IsPersistent(options)) return config;

        var (old, rest) = TakeKey(config, name);
        var changed = value == null
            ? await Lists(
                L.KeyDelete,
                key,
                I(1),
                old ?? Empty
            )
            : await Lists(
                L.KeyStore,
                key,
                I(1),
                old ?? Empty,
                T(key, value)
            );

        return new Cons(T(name, changed), rest);
    }

    // get_env_key/3 puts the unvisited tail before the reversed prefix on
    // a hit. sys:get_state/1 exposes this order in the persistent configuration.
    private static (Term? Value, Term Remaining) TakeKey(Term list, Term key)
    {
        Term seen = Empty;
        for (var entries = list; entries is Cons cell; entries = cell.Tail)
        {
            if (cell.Head is TupleTerm { Items: [var name, var value] } && name.Equals(key))
                return (value, Cons.From(Cons.Items(cell.Tail), seen));
            seen = new Cons(cell.Head, seen);
        }

        return (null, list);
    }

    private static Term Merge(Term old, Term changes, bool applications = false)
    {
        Term result = Empty;
        foreach (var item in Cons.Items(old))
        {
            var (key, value) = Pair(item);
            var (replacement, rest) = TakeKey(changes, key);
            if (replacement != null)
                value = applications ? Merge(value, replacement) : replacement;
            result = new Cons(T(key, value), result);
            changes = rest;
        }

        return Cons.From(Cons.Items(changes), result);
    }

    private async ValueTask<Term> ConfigDiff(Term current, Term previous)
    {
        Term changed = Empty;
        Term added = Empty;
        while (current is Cons cell)
        {
            if (previous is Nil)
                return T(changed, Cons.From(Cons.Items(current), added), Empty);
            var (key, value) = Pair(cell.Head);
            var found = await Lists(
                L.KeyFind,
                key,
                I(1),
                previous
            );
            switch (found)
            {
                case TupleTerm { Items: [var oldKey, var oldValue] } when oldKey.Equals(key):
                    previous = await Lists(
                        L.KeyDelete,
                        key,
                        I(1),
                        previous
                    );
                    if (!value.Equals(oldValue)) changed = new Cons(cell.Head, changed);
                    break;
                case Atom { Name: P.False }:
                    added = new Cons(cell.Head, added);
                    break;
                default:
                    throw Choice(found);
            }
            current = cell.Tail;
        }
        if (current is not Nil) throw Clause();
        Term removed = Empty;
        foreach (var entry in Cons.Items(previous)) removed = new Cons(Pair(entry).Key, removed);

        return T(changed, added, removed);
    }

    private static (Term Key, Term Value) Pair(Term item) => item is TupleTerm { Items: [var key, var value] }
        ? (key, value) : throw Clause();
}
