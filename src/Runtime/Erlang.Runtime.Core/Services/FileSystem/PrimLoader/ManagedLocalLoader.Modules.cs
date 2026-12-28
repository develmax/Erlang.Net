// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader
{
    private async ValueTask<Term> GetFile(Term state, Term path, Term paths)
    {
        if (paths is Nil || !await IsBasename(path)) return await GetOne(state, path);
        while (paths is Cons cell)
        {
            var result = await GetOne(state, Join(cell.Head, path));
            if (result is not TupleTerm { Items: [Atom { Name: F.Error }, var reason] }
                || reason is Atom { Name: N.ManyFiles } || cell.Tail is Nil) return result;
            paths = cell.Tail;
        }

        return Failure(N.Missing);
    }

    private async ValueTask<Term> GetOne(Term state, Term path)
    {
        var value = await Primitive(state, F.ReadFile, path);

        return value switch
        {
            TupleTerm { Items: [Atom { Name: F.Ok }, var bytes] } => Term.Tuple(Ok, bytes, path),
            TupleTerm { Items: [Atom { Name: F.Error }, _] } => value,
            _ => throw Choice(value)
        };
    }

    private async ValueTask<Term> GetModules(
        Term state,
        Term modules,
        Term callback,
        Term paths
    )
    {
        foreach (var path in Cons.Items(paths))
        {
            if (await SplitName(Primary(state), path) is TupleTerm { Items: [Atom { Name: N.Archive }, _, _] })
                return await Serial(
                    state,
                    modules,
                    callback,
                    paths
                );
        }

        return await Parallel(modules, callback, paths);
    }

    private async ValueTask<Term> Filename(Term module)
    {
        if (module is not Atom atom) throw new ErlangException(ErlangErrorReasons.BadArgument);

        return Append(Term.String(atom.Name), await Init(N.BinaryExtension));
    }

    private async ValueTask<Term> Serial(
        Term state,
        Term modules,
        Term callback,
        Term paths
    )
    {
        Term successful = Nil.Value;
        Term failed = Nil.Value;
        foreach (var module in Cons.Items(modules))
        {
            var result = await GetFile(state, await Filename(module), paths);
            if (result is TupleTerm { Items: [Atom { Name: F.Ok }, var bytes, var path] })
                result = await Process(
                    module,
                    path,
                    bytes,
                    callback
                );
            Collect(
                module,
                result,
                ref successful,
                ref failed
            );
        }

        return Success(Pair(successful, failed));
    }

    private static void Collect(
        Term module,
        Term value,
        ref Term successful,
        ref Term failed
    )
    {
        if (value is TupleTerm { Items: [Atom { Name: F.Ok }, var result] })
            successful = new Cons(Pair(module, result), successful);
        else if (value is TupleTerm { Items: [Atom { Name: F.Error }, var reason] })
            failed = new Cons(Pair(module, reason), failed);
        else throw Choice(value);
    }

    private async ValueTask<Term> Parallel(Term modules, Term callback, Term paths)
    {
        var reference = context.Runtime.MakeReference();
        var launch = Closures.Bind(
            N.Parallel,
            context.Self,
            reference,
            modules,
            callback,
            paths
        );
        _ = await Bif(N.Spawn, launch);
        Term successful = Nil.Value;
        Term failed = Nil.Value;
        int count = Cons.Items(modules).Count();
        while (count-- > 0)
        {
            var message = await context.ReceiveAsync(value =>
                value is TupleTerm { Items: [ReferenceTerm id, _, TupleTerm { Items: [Atom { Name: F.Ok or F.Error }, _] }] } row
                    && reference.Equals(id) ? row : null);
            Collect(
                message!.Items[1],
                message.Items[2],
                ref successful,
                ref failed
            );
        }

        return Success(Pair(successful, failed));
    }

    private async ValueTask<Term> Launch(IReadOnlyList<Term> env)
    {
        var schedulers = (Integer)await Bif(N.SystemInfo, Term.A(N.Schedulers));
        int count = (int)schedulers.Value;
        int maximum = Math.Min(count + (count >> 1), MaximumWorkers);
        int running = 0;
        var modules = env[2];
        var parent = Pair(env[0], env[1]);
        while (true)
        {
            if (running > maximum)
            {
                _ = await context.ReceiveAsync(value => value is TupleTerm
                { Items: [Atom { Name: N.Down }, _, Atom { Name: N.Process }, _, _] } ? value : null);
                --running;
                continue;
            }
            if (modules is not Cons cell) return Ok;
            var worker = Closures.Bind(
                N.Worker,
                env[4],
                cell.Head,
                parent,
                env[3]
            );
            _ = await Bif(N.SpawnMonitor, worker);
            ++running;
            modules = cell.Tail;
        }
    }

    private async ValueTask<Term> Worker(IReadOnlyList<Term> env)
    {
        var paths = env[0];
        var module = env[1];
        var parent = (TupleTerm)env[2];
        var filename = await Filename(module);
        Term result = Failure(N.Missing);
        foreach (var folder in Cons.Items(paths))
        {
            var path = Join(folder, filename);
            Term response;
            try
            {
                response = await File(F.ReadFile, path);
            }
            catch (ErlangException error)
            {
                result = Pair(Error, Pair(Term.A(N.Crash), error.Reason));
                break;
            }
            if (response is TupleTerm { Items: [Atom { Name: F.Ok }, var bytes] })
            {
                result = await Process(
                    module,
                    path,
                    bytes,
                    env[3]
                );
                break;
            }
            _ = await CheckFile(N.GetModules, path, response);
        }

        return context.Runtime.Send((Pid)parent.Items[0], Term.Tuple(parent.Items[1], module, result));
    }

    private async ValueTask<Term> Process(
        Term module,
        Term path,
        Term bytes,
        Term callback
    )
    {
        try
        {
            var result = await Apply(
                callback,
                module,
                path,
                bytes
            );

            return result is TupleTerm { Items: [Atom { Name: F.Ok or F.Error }, _] }
                ? result : Pair(Error, Pair(Term.A(N.Returned), result));
        }
        catch (ErlangException error)
        {
            return Pair(Error, Pair(Term.A(N.Crash), error.Reason));
        }
    }
}
