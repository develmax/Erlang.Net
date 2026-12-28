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

internal sealed partial class ApplicationEnvironmentController(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (function, arity, line) in N.Calls)
                target.RegisterReviewedManagedLibrary789(
                    P.Controller,
                    function,
                    arity,
                    (caller, args) => new ApplicationEnvironmentController(caller).Invoke(function, line, args)
                );
        }));

    private async ValueTask<Term> Invoke(string function, int line, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(P.Controller, function);

        ErlangException Clause() => FileSource.Error(
            context,
            function,
            args,
            A(ErlangErrorReasons.FunctionClause),
            line,
            module: P.Controller,
            source: N.Source
        );

        switch (function)
        {
            case API.Start:
                return await Start(args[0]);
            case P.IsRunning when args[0] is not Atom:
                throw Clause();
            case P.LoadApplication:
            case P.UnloadApplication:
            case N.Control:
            case P.IsRunning:
                return await Request(T(A(function), args[0]), Infinity);
            case API.WhichApplications:
            case API.Info:
                return await Request(A(function), args.Count == 0 ? null : args[0]);
            case API.LoadedApplications:
                return await LoadedApplications();
            case P.GetPidEnv:
            case P.GetPidAllEnv:
            case P.GetPidKey:
            case P.GetPidAllKey:
            case API.GetApplication:
            case API.StartType:
                return await ByMaster(function, args);
            case API.GetEnv:
                return await ReadEnvironment(args[0], args[1], args.Count == 3 ? args[2] : null);
            case API.GetAllEnv:
                return await AllEnvironment(args[0]);
            case API.GetKey:
                return await Key(args[0], args[1]);
            case API.GetAllKey:
                return await AllKeys(args[0]);
            case P.GetMaster:
                return await Lookup(T(A(P.Master), args[0]), Undefined);
            case P.GetApplicationModule:
                return await ByModule(args[0]);
            case API.SetEnv:
            case API.UnsetEnv:
                return await WriteEnvironment(function, args);
            case N.HandleCall:
                return await HandleCall(args, Clause);
            case N.HandleInfo:
                return await HandleInfo(args[0], args[1]);
            case N.Terminate:
                return await Terminate(args[0], args[1]);
            case N.CodeChange:
                return Success(args[1]);
            case N.GetLoaded:
                return await GetLoaded(args[0]);
            case N.Diff:
                return await ConfigDiff(args[0], args[1]);
            default:
                throw Clause();
        }
    }

    private ValueTask<Term> Call(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private ValueTask<Term> Runtime(string function, params Term[] args) => Call(P.Erlang, function, args);

    private ValueTask<Term> Lists(string function, params Term[] args) => Call(L.Module, function, args);

    private ValueTask<Term> Table(string function, params Term[] args) => Call(E.Module, function, [A(N.Table), .. args]);

    private ValueTask<Term> Lookup(Term key, Term fallback) => Table(
        RuntimeEtsLookupNames.Function,
        key,
        I(2),
        fallback
    );

    private ValueTask<Term> Property(string name, Term options, Term fallback) => Call(
        ProplistModuleNames.Module,
        ProplistModuleNames.GetValue,
        A(name),
        options,
        fallback
    );

    private async ValueTask<Term> Request(Term request, Term? timeout = null)
    {
        var result = timeout == null
            ? await Call(
                P.GenServer,
                N.Call,
                A(P.Controller),
                request
            )
            : await Call(
                P.GenServer,
                N.Call,
                A(P.Controller),
                request,
                timeout
            );
        if (result is TupleTerm { Items: [Atom { Name: P.Error }, Atom { Name: N.Terminating }] })
            throw new ErlangException(A(N.Terminating), ErlangExceptionClasses.Exit);

        return result;
    }

    private static TupleTerm T(params Term[] items) => Term.Tuple(items);

    private static TupleTerm Success(Term value) => T(Ok, value);

    private static TupleTerm Error(Term reason) => T(A(P.Error), reason);

    private static TupleTerm Failure(string name, Term value) => Error(T(A(name), value));

    private static Atom Ok => A(P.Ok);

    private static Atom True => A(P.True);

    private static Atom False => A(P.False);

    private static Atom Undefined => A(P.Undefined);

    private static Atom Infinity => A(P.Infinity);

    private static Term Empty => Nil.Value;

    private static bool IsTrue(Term value) => value is Atom { Name: P.True };

    private static ErlangException Throw(Term value) => new(value, ErlangExceptionClasses.Throw);

    private static ErlangException Choice(Term value) => new(T(A(ErlangErrorReasons.CaseClause), value));

    private static ErlangException Clause() => new(ErlangErrorReasons.FunctionClause);
}
