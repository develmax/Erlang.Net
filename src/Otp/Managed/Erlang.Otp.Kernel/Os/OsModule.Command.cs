// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2026. All Rights Reserved.
// C# port of OTP-29.2.1 lib/kernel/src/os.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.OsNames;
using L = Erlang.OsLines;

namespace Erlang;

internal sealed partial class OsModule
{
    private async ValueTask<Term> Command(IReadOnlyList<Term> args)
    {
        if (args.Count == 2 && args[1] is not MapTerm)
            throw BadArgument(Cmd, args, A(OsNativeNames.BadOption));
        var opts = args.Count == 2 ? (MapTerm)args[1] : new MapTerm([]);
        var max = opts.TryGet(A(MaxSize), out var limit) ? limit! : A(FileProtocol.Infinity);
        var status = opts.TryGet(A(ExceptionOnFailure), out var tracked) ? tracked! : A(ErlangBooleanAtoms.False);

        try
        {
            using var site = Site(Cmd, args.Count, args.Count == 1 ? L.Command : L.CommandOptions);

            return await Execute(args[0], max, status);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Throw)
        {
            if (error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
                throw BadArgument(Cmd, args);
            if (error.Reason is TupleTerm { Items: [Atom { Name: PortNames.Open }, _] })
                throw BadArgument(Cmd, args, error.Reason);
            if (args.Count == 2 && error.Reason is TupleTerm { Items: [Atom { Name: CmdFailed }, _, _] })
            {
                using var site = Site(Cmd, 2, L.Failed);
                throw Error(error.Reason);
            }

            throw;
        }
    }

    private async ValueTask<Term> Execute(Term command, Term max, Term status)
    {
        (Term Name, Term Options, Term Input, BitString End) spawn;
        using (Site(DoCmd, 2, L.Spawn))
        {
            var type = await Call(OsNativeNames.Module, OsNativeNames.Type);
            spawn = await Prepare(type, await ValidateCommand(command), status);
        }
        Term port;
        try
        {
            port = await Bif(PortNames.Open, Term.Tuple(A(PortNames.Spawn), spawn.Name), spawn.Options);
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            throw new ErlangException(Term.Tuple(A(PortNames.Open), error.Reason), ErlangExceptionClasses.Throw);
        }

        Term reference;
        using (Site(DoCmd, 2, L.Monitor))
            reference = await Bif(FileProtocol.Monitor, A(PortKind), port);
        using (Site(DoCmd, 2, L.Send))
        {
            var sent = await Bif(PortNames.Command, port, spawn.Input);
            if (sent is not Atom { Name: ErlangBooleanAtoms.True })
                throw Error(Term.Tuple(A(ErlangErrorReasons.BadMatch), sent));
        }
        bool track = status is Atom { Name: ErlangBooleanAtoms.True };
        (Term Output, Term Status) result;
        using (Site(DoCmd, 2, L.Receive))
            result = await ReadCommand(
                port,
                reference,
                spawn.End,
                max,
                status
            );
        using (Site(DoCmd, 2, L.Demonitor))
            await Bif(FileProtocol.Demonitor, reference, Term.List(A(FileProtocol.Flush)));
        Term text;
        using (Site(DoCmd, 2, L.Decode))
            text = await Call(UnicodeNativeNames.Module, UnicodeNativeNames.ToList, result.Output);
        if (text is not (Cons or Nil))
        {
            using var site = Site(DoCmd, 2, L.Bytes);
            text = await Bif(ErlangDataBifNames.BinaryToList, await Bif(ErlangDataBifNames.IolistToBinary, result.Output));
        }
        if (track && !result.Status.Equals(Term.I(0)))
            throw new ErlangException(Term.Tuple(A(CmdFailed), text, result.Status), ErlangExceptionClasses.Throw);

        return text;
    }

    private async ValueTask<Term> ValidateCommand(Term command)
    {
        try
        {
            var value = command is Atom ? await Bif(ErlangAtomBifNames.AtomToList, command) : command;
            if (await HasTerminator(value))
                return await Call(
                    StringFloatNativeNames.Module,
                    Trim,
                    value,
                    A(Trailing),
                    Term.List(Term.I(0))
                );

            return value;
        }
        catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
        {
            throw new ErlangException(A(ErlangErrorReasons.BadArgument), ErlangExceptionClasses.Throw);
        }
    }

    // validate2/1 short-circuits the enclosing list when a nested list has a terminator.
    private async ValueTask<bool> HasTerminator(Term value)
    {
        var pending = new Stack<Term>();
        bool zeros = false;
        int work = 0;
        while (true)
        {
            if (++work == PrimFileEncodingNames.WorkSlice)
            {
                work = 0;
                await context.BumpReductionsAsync(PrimFileEncodingNames.WorkSlice);
            }
            if (value is Nil)
            {
                if (!pending.TryPop(out value!))
                    return zeros;
                continue;
            }
            if (value is not Cons cell)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            if (cell.Head is Cons or Nil)
            {
                pending.Push(cell.Tail);
                value = cell.Head;
                continue;
            }
            if (cell.Head is not Integer number || number.Value < 0 || zeros && !number.Value.IsZero)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            if (number.Value.IsZero && !zeros)
            {
                pending.Clear();
                zeros = true;
            }
            value = cell.Tail;
        }
    }
}
