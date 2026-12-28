// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    private async ValueTask<Term> Open(Term archive, Term options)
    {
        var entry = Functions.Bind(N.Server, context.Self);
        var server = (Pid)await Bif(N.SpawnLink, entry);

        return await Request(server, Term.Tuple(Term.A(N.OpenRequest), archive, options));
    }

    private ValueTask<Term> SendRequest(string name, IReadOnlyList<Term> args)
    {
        if (args[^1] is not Pid server)
        {
            int line = name switch
            {
                N.Get => args.Count == 1 ? 789 : 814,
                N.GetCrc => 825,
                N.Close => 799,
                _ => 837
            };
            throw Clause(name, line, args.ToArray());
        }
        Term message = name switch
        {
            N.Get when args.Count == 2 => Term.Tuple(Term.A(N.GetRequest), args[0]),
            N.Get => Term.A(N.GetRequest),
            N.GetCrc => Term.Tuple(Term.A(N.CrcRequest), args[0]),
            N.Close => Term.A(N.CloseRequest),
            _ => Term.A(N.ListRequest)
        };

        return Request(server, message);
    }

    private async ValueTask<Term> Request(Pid server, Term message)
    {
        context.Runtime.SendTraced(context, server, Term.Tuple(context.Self, message));

        return (await context.ReceiveAsync(value =>
            value is TupleTerm { Items: [Pid from, var reply] } && from.Equals(server) ? reply : null))!;
    }

    private async ValueTask<Term> Server(Pid parent)
    {
        _ = await Bif(N.ProcessFlag, Term.A(N.TrapExit), Boolean(true));
        TupleTerm? state = null;
        while (true)
        {
            var message = await context.ReceiveAsync(term => term);
            if (message is TupleTerm { Items: [Atom { Name: N.Exit }, var exited, var reason] } && exited.Equals(parent))
            {
                _ = await CloseState(state);
                throw new ErlangException(Term.Tuple(Term.A(N.ParentDied), reason), ErlangExceptionClasses.Exit);
            }
            if (message is not TupleTerm { Items: [var from, var request] })
                return Failure(Term.A(N.MessageError));
            Term result;
            bool stop = false;
            switch (request)
            {
                case TupleTerm { Items: [Atom { Name: N.OpenRequest }, var archive, var options] }:
                    using (Frame(N.ServerLoop, 2, 1829))
                        result = await Catch(
                            N.HandleOpen,
                            2,
                            1716,
                            () => CreateState(archive, options)
                        );
                    if (result is TupleTerm { Items: [Atom { Name: F.Ok }, TupleTerm opened] })
                    {
                        state = opened;
                        result = Success(context.Self);
                    }
                    else
                        stop = true;
                    break;
                case Atom { Name: N.CloseRequest }:
                    result = await CloseState(state);
                    stop = true;
                    break;
                case Atom { Name: N.GetRequest }:
                    using (Frame(N.ServerLoop, 2, 1839))
                        result = await Catch(
                            N.HandleGet,
                            1,
                            1748,
                            () => Get(state, null)
                        );
                    break;
                case TupleTerm { Items: [Atom { Name: N.GetRequest }, var name] }:
                    using (Frame(N.ServerLoop, 2, 1842))
                        result = await Catch(
                            N.HandleGet,
                            2,
                            1774,
                            () => Get(state, name)
                        );
                    break;
                case TupleTerm { Items: [Atom { Name: N.CrcRequest }, var name] }:
                    using (Frame(N.ServerLoop, 2, 1845))
                    using (Frame(N.FunctionGetCrc, 2, 1769))
                    {
                        var pair = await Search(state!, name);
                        if (pair == null) throw context.CaptureSourceFailure(Throw(N.Missing));
                        result = Success(Pair(pair.Items[1]).Items[1]);
                    }
                    break;
                case Atom { Name: N.ListRequest }:
                    result = state == null ? Failure(Term.A(F.Invalid)) : Success(DirectoryList(state));
                    break;
                case Atom { Name: N.StateRequest }:
                    result = state == null ? Term.A(N.NotOpen) : state;
                    break;
                default:
                    return Failure(Term.A(N.MessageError));
            }
            var reply = Term.Tuple(context.Self, result);
            if (from is Pid destination)
                context.Runtime.SendTraced(context, destination, reply);
            else
                _ = await Bif(N.Send, from, reply);
            if (stop) return reply;
        }
    }

    private async ValueTask<Term> CreateState(Term source, Term arguments)
    {
        Options settings;
        using (Frame(N.DoOpen, 2, 1724))
            settings = await Parse(Operation.Open, source, arguments);
        var state = await DeviceOpen(settings.Input, source, settings.Modes(F.Read));
        var input = new InputChannel(this, settings.Input, state);
        try
        {
            Directory directory;
            using (Frame(N.DoOpen, 2, 1731))
                directory = await Central(input, settings, Operation.Open);
            var stream = await Call(Z.Module, Z.Open);

            return Success(Term.Tuple(
                Term.A(N.OpenZip),
                directory.Comment,
                Cons.From(directory.Entries),
                input.State,
                Functions.Bind(settings.Input ? N.Input : N.Disk),
                Functions.Bind(settings.Output ? N.Input : N.Disk),
                stream,
                settings.Cwd,
                Boolean(settings.Skip),
                settings.Extra
            ));
        }
        catch
        {
            _ = await input.Close();
            throw;
        }
    }

    private async ValueTask<Term> CloseState(TupleTerm? state)
    {
        if (state == null) return Failure(Term.A(F.Invalid));
        _ = await Apply(state.Items[StateReader], Term.A(F.Close), state.Items[StateInput]);

        return await Call(Z.Module, Z.Close, state.Items[StateZlib]);
    }

    private static Term DirectoryList(TupleTerm state)
        => new Cons(Comment(state.Items[StateComment]),
            Cons.From(Cons.Items(state.Items[StateFiles]).Select(value => Pair(value).Items[0])));

    private async ValueTask<TupleTerm?> Search(TupleTerm state, Term name)
    {
        foreach (TupleTerm pair in Cons.Items(state.Items[StateFiles]))
        {
            var entry = (TupleTerm)pair.Items[0];
            if (IsTrue(await Call(
                StringFloatNativeNames.Module,
                N.Equal,
                entry.Items[EntryName],
                name,
                Boolean(false),
                Term.A(N.Normalization)
            )))
                return pair;
        }

        return null;
    }

    private async ValueTask<Term> Get(TupleTerm? state, Term? name)
    {
        if (state == null) throw Throw(F.Invalid);
        var settings = new Options
        {
            Input = state.Items[StateReader].Equals(Functions.Bind(N.Input)),
            Output = state.Items[StateWriter].Equals(Functions.Bind(N.Input)),
            Cwd = state.Items[StateCwd],
            Cooked = true,
            Skip = name == null && IsTrue(state.Items[StateSkipDirs]),
            Extra = state.Items[StateExtras]
        };
        var input = new InputChannel(this, settings.Input, state.Items[StateInput]);
        var stream = state.Items[StateZlib];
        if (name == null)
        {
            using var frame = Frame(N.DoGet, 1, 1760);

            return Success(await ReadFiles(
                input,
                Cons.Items(state.Items[StateFiles]),
                stream,
                settings
            ));
        }
        var entry = await Search(state, name);
        if (entry == null) throw Throw(N.Missing);
        using var get = Frame(N.DoGet, 2, 1785);
        var result = await ReadEntry(
            input,
            entry,
            stream,
            settings
        );
        if (result is not { Directory: false } file) throw Throw(N.Missing);

        return Success(await Device(settings.Output, Term.A(N.Flush), file.Value));
    }

    private async ValueTask<Term> Fold(Term function, Term acc, Term source)
    {
        while (source is TupleTerm { Items: [_, var archive] }) source = archive;
        if (function is not FunctionTerm { Arity: 4 }) return Failure(Term.A(F.Invalid));
        var result = await Open(source, Term.List(Term.A(N.Memory)));
        if (result is TupleTerm { Items: [Atom { Name: F.Error }, Atom { Name: N.BadEnd }] })
            return Failure(Term.String(N.NotArchive));
        if (result is not TupleTerm { Items: [Atom { Name: F.Ok }, Pid server] }) return result;
        var files = await Request(server, Term.A(N.ListRequest));
        if (files is not TupleTerm { Items: [Atom { Name: F.Ok }, var list] }) throw Match(files);
        foreach (TupleTerm entry in Cons.Items(list))
        {
            if (entry.Items[0] is Atom { Name: N.ArchiveComment }) continue;
            var name = entry.Items[EntryName];
            var info = Functions.Bind(N.GetInfo, entry.Items[EntryInfo]);
            var bytes = await IsDirectory(name) ? Functions.Bind(N.GetEmpty) : Functions.Bind(N.GetBin, server, name);
            acc = await Apply(
                function,
                name,
                info,
                bytes,
                acc
            );
        }
        var closed = await Request(server, Term.A(N.CloseRequest));
        if (!closed.Equals(Ok)) throw Match(closed);

        return Success(acc);
    }

    private async ValueTask<Term> GetBin(Pid server, Term name)
    {
        var result = await Request(server, Term.Tuple(Term.A(N.GetRequest), name));

        return result switch
        {
            TupleTerm { Items: [Atom { Name: F.Ok }, TupleTerm { Items: [var file, var bytes] }] } when file.Equals(name) => bytes,
            TupleTerm { Items: [Atom { Name: F.Error }, var reason] } => throw Throw(Term.Tuple(name, reason)),
            _ => throw Choice(result)
        };
    }
}
