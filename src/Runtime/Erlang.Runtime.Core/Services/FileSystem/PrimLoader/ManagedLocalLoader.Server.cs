// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader
{
    private async ValueTask<Term> Start()
    {
        var pid = await Bif(N.Spawn, Closures.Bind(N.Main, context.Self));

        return (await context.ReceiveAsync(message => message switch
        {
            TupleTerm { Items: [Pid child, Atom { Name: F.Ok }] } when child.Equals(pid) => Success(pid),
            TupleTerm { Items: [Atom { Name: N.Exit }, Pid child, var reason] } when child.Equals(pid) => Pair(Error, reason),
            _ => null
        }))!;
    }

    private async ValueTask<Term> Request(Term command)
    {
        var loader = context.Runtime.WhereIs(N.Module);
        _ = await Bif(N.Send, loader, Pair(context.Self, command));

        return (await context.ReceiveAsync(message => message switch
        {
            TupleTerm { Items: [var from, var result] } when from.Equals(loader) => result,
            TupleTerm { Items: [Atom { Name: N.Exit }, var from, _] } when from.Equals(loader) => Error,
            _ => null
        }))!;
    }

    private async ValueTask<Term> Initialize()
    {
        var flag = await Init(InitializationNames.GetArgument, Term.A(N.Debug));
        var debug = flag switch
        {
            TupleTerm { Items: [Atom { Name: F.Ok }, _] } => Yes,
            Atom { Name: F.Error } => No,
            _ => throw Choice(flag)
        };

        return Term.Tuple(Term.A(N.State), debug, Undefined);
    }

    private static Term Primary(Term state)
        => state is TupleTerm { Items: [Atom { Name: N.State }, _, var file] }
            ? file : throw BadRecord(state);

    private async ValueTask Debug(Term state, Term message)
    {
        if (state is not TupleTerm { Items: [Atom { Name: N.State }, var flag, _] })
            throw Clause(
                N.Debug,
                138,
                state,
                message
            );
        if (flag is Atom { Name: N.True })
            _ = await Bif(N.Display, message);
        else if (flag is not Atom { Name: N.False })
            throw Choice(flag);
    }

    private async ValueTask<Term> Configuration()
    {
        var value = await InvokeModule(PersistentTermNativeNames.Module, N.Get, Term.A(N.Module));
        if (value is TupleTerm { Items: [Atom { Name: N.Efile }, var file] }) return file;
        if (value is Atom { Name: LocalLoaderReportNames.Internet })
            throw new NotSupportedException(N.ConfigError);

        throw Choice(value);
    }

    private ValueTask<Term> Configure(Term state)
        => InvokeModule(
            PersistentTermNativeNames.Module,
            N.Put,
            Term.A(N.Module),
            Pair(Term.A(N.Efile), Primary(state))
        );

    private async ValueTask<Term> Server(Pid parent)
    {
        context.TrapExits = true;
        _ = await Bif(N.Register, Term.A(N.Module), context.Self);
        var type = await Init(InitializationNames.GetArgument, Term.A(N.Loader));
        if (type is TupleTerm { Items: [Atom { Name: F.Ok }, Cons { Head: Cons { Head: var choice, Tail: Nil }, Tail: Nil }] })
        {
            if (!choice.Equals(Term.String(N.Efile))) throw new NotSupportedException(N.ConfigError);
        }
        else if (type is not Atom { Name: F.Error }) throw Choice(type);
        if (await File(N.GetCwd) is TupleTerm { Items: [Atom { Name: F.Error }, _] })
        {
            _ = await Bif(N.Display, Term.String(N.InvalidReport));
            throw new ErlangException(Failure(N.InvalidDirectory), ErlangExceptionClasses.Exit);
        }

        context.Runtime.Send(parent, Pair(context.Self, Ok));
        var state = await Initialize();
        _ = await Configure(state);
        Term paths = Nil.Value;
        while (true)
        {
            var message = await context.ReceiveAsync(value => value, Idle);
            switch (message)
            {
                case null:
                    await Purge();
                    continue;
                case TupleTerm { Items: [Atom { Name: N.Exit }, var id, var reason] } when parent.Equals(id):
                    throw new ErlangException(reason, ErlangExceptionClasses.Exit);
                case TupleTerm { Items: [Pid caller, TupleTerm { Items: [Atom { Name: N.SetPath }, var names] }] }:
                    context.Runtime.Send(caller, Pair(context.Self, Ok));
                    paths = Paths(names);
                    continue;
                case TupleTerm { Items: [Pid client, var command] }:
                    var (response, next) = await Handle(command, state, paths);
                    if (response == null) return Ok;
                    state = next;
                    context.Runtime.Send(client, Pair(context.Self, response));
                    _ = await Bif(N.Gc);
                    break;
            }
        }
    }

    private async ValueTask<(Term? Response, Term State)> Handle(Term command, Term state, Term paths)
    {
        switch (command)
        {
            case TupleTerm { Items: [Atom { Name: N.GetPath }, _] }:
                return (Success(paths), state);
            case Atom { Name: N.Purge }:
                await Purge();

                return (Ok, state);
            case TupleTerm { Items: [Atom { Name: N.GetModules }, TupleTerm { Items: [var modules, var fn] }] }:
                return (await GetModules(
                    state,
                    modules,
                    fn,
                    paths
                ), state);
            case TupleTerm { Items: [Atom { Name: N.GetModules }, TupleTerm { Items: [var list, var callback, var explicitPaths] }] }:
                return (await GetModules(
                    state,
                    list,
                    callback,
                    explicitPaths
                ), state);
        }

        // Only the efile requests under ?SAFE2 convert a caught EXIT to an error.
        try
        {
            switch (command)
            {
                case TupleTerm { Items: [Atom { Name: N.GetFile }, var target] }:
                    return (await GetFile(state, target, paths), state);
                case TupleTerm { Items: [Atom { Name: N.ListDir or F.ReadFile or N.ReadInfo or N.LinkInfo } operation, var name] }:
                    return (await Primitive(state, operation.Name, name), state);
                case TupleTerm { Items: [Atom { Name: N.PrimaryRequest }, var file, var bytes, var info, var parser] }:
                    var result = await ChangePrimary(
                        state,
                        file,
                        bytes,
                        info,
                        parser
                    );
                    _ = await Configure(result.State);

                    return result;
                default:
                    return (null, state);
            }
        }
        catch (ErlangException error) when (error.ExceptionClass != ErlangExceptionClasses.Throw)
        {
            var reason = error.ExceptionClass == ErlangExceptionClasses.Error
                ? Pair(error.Reason, error.StackTraceTerm) : error.Reason;

            return (Pair(Error, reason), state);
        }
    }
}
