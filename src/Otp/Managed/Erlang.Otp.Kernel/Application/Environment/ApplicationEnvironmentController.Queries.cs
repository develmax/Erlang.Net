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
    private static TupleTerm Loaded(Term name) => T(A(N.Loaded), name);

    private static TupleTerm EnvironmentKey(Term name, Term key) => T(A(P.Env), name, key);

    private async ValueTask<Term> ReadEnvironment(Term name, Term key, Term? fallback)
    {
        var entry = EnvironmentKey(name, key);
        if (fallback is not null) return await Lookup(entry, fallback);
        var sentinel = await Runtime(N.MakeRef);
        var value = await Lookup(entry, sentinel);

        return value.Equals(sentinel) ? Undefined : Success(value);
    }

    private async ValueTask<Term> AllEnvironment(Term name)
    {
        var rows = await Table(N.Match, T(EnvironmentKey(name, A(N.First)), A(N.Second)));

        return Cons.From(Cons.Items(rows).Select(row => row is Cons { Head: var key, Tail: Cons { Head: var value, Tail: Nil } }
            ? T(key, value)
            : throw Clause()));
    }

    private async ValueTask<Term> ByMaster(string function, IReadOnlyList<Term> args)
    {
        var matches = await Table(N.Match, T(T(A(P.Master), A(N.First)), args[0]));
        if (matches is not Cons { Head: Cons { Head: var app, Tail: Nil }, Tail: Nil })
            return function is P.GetPidAllEnv or P.GetPidAllKey ? Empty : Undefined;

        return function switch
        {
            P.GetPidEnv => await ReadEnvironment(app, args[1], null),
            P.GetPidAllEnv => await AllEnvironment(app),
            P.GetPidKey => await Key(app, args[1]),
            P.GetPidAllKey => await AllKeys(app),
            API.GetApplication => Success(app),
            API.StartType => await Request(T(A(function), app), Infinity),
            _ => throw Clause()
        };
    }

    private async ValueTask<Term> ByModule(Term module)
    {
        var pattern = T(Loaded(A(N.First)), ApplicationDescriptor.KeyPattern(N.Modules, N.Second)!);
        var rows = await Table(N.Match, pattern);
        foreach (var row in Cons.Items(rows))
        {
            if (row is not Cons { Head: var name, Tail: Cons { Head: var modules, Tail: Nil } }) throw Clause();
            if (IsTrue(await Lists(L.Member, module, modules))) return Success(name);
        }

        return Undefined;
    }

    private async ValueTask<Term> Key(Term name, Term key)
    {
        if (key is not Atom atom) return Undefined;
        if (atom.Name == P.Env)
            return IsTrue(await Table(E.Member, Loaded(name))) ? Success(await AllEnvironment(name)) : Undefined;
        var pattern = ApplicationDescriptor.KeyPattern(atom.Name, N.First);
        if (pattern is null) return Undefined;
        var rows = await Table(N.Match, T(Loaded(name), pattern));

        return rows switch
        {
            Cons { Head: Cons { Head: var value, Tail: Nil }, Tail: Nil } => Success(value),
            Nil => Undefined,
            _ => throw Choice(rows)
        };
    }

    private async ValueTask<Term> AllKeys(Term name)
    {
        var rows = await Table(E.Lookup, Loaded(name));
        if (rows is not Cons { Head: TupleTerm { Items: [_, var value] }, Tail: Nil }) return Undefined;

        return Success(ApplicationDescriptor.Read(value).Keys(await AllEnvironment(name)));
    }

    private ValueTask<Term> LoadedApplications()
    {
        var match = T(Loaded(A(N.First)), ApplicationDescriptor.LoadedPattern());
        var result = Term.List(T(T(A(N.First), A(N.Second), A(N.Third))));

        return Table(E.Select, Term.List(T(match, Empty, result)));
    }

    private Atom NameOf(Term app)
    {
        if (app is Atom name) return name;
        if (app is TupleTerm { Items: [Atom { Name: ApplicationModule.Name }, Atom id, _] }) return id;

        var failure = Failure(P.BadApplication, app);
        var source = FileSource.Error(
            context,
            P.GetApplName,
            [app],
            failure,
            N.InvalidApplicationLine,
            arity: 1,
            module: P.Controller,
            source: N.Source
        );

        throw new ErlangException(failure, ErlangExceptionClasses.Throw)
        {
            ExplicitStackTrace = true,
            StackTraceTerm = source.StackTraceTerm
        };
    }

    private async ValueTask<Term> GetLoaded(Term app)
    {
        var rows = await Table(E.Lookup, Loaded(NameOf(app)));

        return rows is Cons { Head: TupleTerm { Items: [_, var value] }, Tail: Nil } ? T(True, value) : False;
    }
}
