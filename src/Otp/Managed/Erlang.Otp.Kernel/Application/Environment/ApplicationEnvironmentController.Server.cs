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
    private async ValueTask<Term> HandleCall(IReadOnlyList<Term> args, Func<ErlangException> clause)
    {
        var state = ApplicationEnvironmentState.Read(args[2]);

        Term Reply(Term response, ApplicationEnvironmentState? next = null)
            => T(A(P.Reply), response, next?.ToRecord() ?? args[2]);

        switch (args[0])
        {
            case Atom { Name: API.Info }:
                return Reply(state.Info(await LoadedApplications()));
            case Atom { Name: API.WhichApplications }:
                return Reply(await RunningApplications(state.Running));
            case TupleTerm { Items: [Atom { Name: P.IsRunning }, var app] }:
                return Reply(await Lists(
                    L.KeyMember,
                    app,
                    I(1),
                    state.Running
                ));
            case TupleTerm { Items: [Atom { Name: API.StartType }, var name] }:
                var starting = await Lists(
                    L.KeyFind,
                    name,
                    I(1),
                    state.Starting
                );

                return Reply(starting switch
                {
                    Atom { Name: P.False } => A(N.Local),
                    TupleTerm { Items: [_, _, var type, _] } => type,
                    _ => throw Choice(starting)
                });
            case TupleTerm { Items: [Atom { Name: API.SetEnv }, var config, var options] }:
                foreach (var item in Cons.Items(config))
                    if (item is TupleTerm { Items: [var application, var pairs] }) await AddEnvironment(application, pairs);

                return await IsPersistent(options)
                    ? Reply(Ok, state with { Configuration = Merge(state.Configuration, config, applications: true) })
                    : Reply(Ok);
            case TupleTerm { Items: [Atom { Name: API.SetEnv }, var section, var key, var value, var setOptions] }:
                var changed = await UpdateEnvironment(
                    state.Configuration,
                    section,
                    key,
                    value,
                    setOptions
                );

                return Reply(Ok, state with { Configuration = changed });
            case TupleTerm { Items: [Atom { Name: API.UnsetEnv }, var owner, var remove, var unsetOptions] }:
                var removed = await UpdateEnvironment(
                    state.Configuration,
                    owner,
                    remove,
                    null,
                    unsetOptions
                );

                return Reply(Ok, state with { Configuration = removed });
            case TupleTerm { Items: [Atom { Name: N.Control }, var controlled] } when args[1] is TupleTerm { Items: [var pid, _] }:
                if (IsTrue(await Lists(
                    L.KeyMember,
                    controlled,
                    I(1),
                    state.Control
                ))) return Reply(False);
                _ = await Runtime(N.Link, pid);

                return Reply(True, state with { Control = new Cons(T(controlled, pid), state.Control) });
            case TupleTerm { Items: [Atom { Name: P.LoadApplication }, var spec] }:
                var result = await LoadApplication(spec, state.Configuration);
                if (!result.Equals(Ok)) return Reply(result);
                var loaded = NameOf(spec);
                if (!await Notify(state.Control, loaded, N.LoadRequest)) return Reply(Ok);
                var waiting = state with { Loading = new Cons(T(loaded, args[1]), state.Loading) };

                return T(A(N.NoReply), waiting.ToRecord());
            case TupleTerm { Items: [Atom { Name: P.UnloadApplication }, var unload] }:
                if (IsTrue(await Lists(
                    L.KeyMember,
                    unload,
                    I(1),
                    state.Running
                ))) return Reply(Failure(P.Running, unload));
                if (await GetLoaded(unload) is not TupleTerm) return Reply(Failure(P.NotLoaded, unload));
                await Unload(unload);
                _ = await Notify(state.Control, unload, N.Unloaded);

                return Reply(Ok);
            default:
                throw clause();
        }
    }

    private async ValueTask<Term> RunningApplications(Term running)
    {
        var result = new List<Term>();
        foreach (var item in Cons.Items(running))
        {
            var (name, id) = Pair(item);
            if (id is TupleTerm { Items: [Atom { Name: N.Distributed }, _] }) continue;
            var entry = await GetLoaded(name);
            if (entry is not TupleTerm { Items: [Atom { Name: P.True }, var record] })
                throw new ErlangException(T(A(ErlangErrorReasons.BadMatch), entry));
            var descriptor = ApplicationDescriptor.Read(record);
            result.Add(T(name, descriptor.Description, descriptor.Version));
        }

        return Cons.From(result);
    }

    private async ValueTask<bool> Notify(Term control, Term name, string signal)
    {
        var found = await Lists(
            L.KeyFind,
            name,
            I(1),
            control
        );
        if (found is not TupleTerm { Items: [_, var receiver] }) return false;
        _ = await Runtime(N.Send, receiver, T(A(signal), name));

        return true;
    }

    private async ValueTask<Term> HandleInfo(Term message, Term current)
    {
        if (message is TupleTerm { Items: [Atom { Name: N.LoadReply }, var name, var result] })
        {
            var state = ApplicationEnvironmentState.Read(current);
            Term seen = Empty;
            for (var rest = state.Loading; rest is Cons cell; rest = cell.Tail)
            {
                if (cell.Head is TupleTerm { Items: [var key, var sender] } && key.Equals(name))
                {
                    _ = await Call(
                        P.GenServer,
                        P.Reply,
                        sender,
                        result
                    );
                    if (result is TupleTerm { Items: [Atom { Name: P.Error }, _] })
                        await Unload(name);
                    else if (!result.Equals(Ok))
                        throw Choice(result);
                    var next = state with { Loading = Cons.From(Cons.Items(seen), cell.Tail) };

                    return T(A(N.NoReply), next.ToRecord());
                }
                seen = new Cons(cell.Head, seen);
            }
        }
        if (message is TupleTerm { Items: [Atom { Name: P.ExitSignal }, var pid, _] })
        {
            _ = await Table(N.MatchDelete, T(T(A(P.Master), A(N.Any)), pid));
            var state = ApplicationEnvironmentState.Read(current);
            var remaining = Cons.Items(state.Control).Where(item => item is not TupleTerm { Items: [_, var linked] }
                || !pid.Equals(linked));
            var next = state with { Control = Cons.From(remaining) };

            return T(A(N.NoReply), next.ToRecord());
        }

        return T(A(N.NoReply), current);
    }
}
