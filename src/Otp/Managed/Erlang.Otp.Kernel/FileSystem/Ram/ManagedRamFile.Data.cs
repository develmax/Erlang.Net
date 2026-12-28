// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/ram_file.erl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using static Erlang.RamFileNames;
using F = Erlang.LocalFileNames;
using P = Erlang.RamFileDriverProtocol;
using K = Erlang.FileProtocol;

namespace Erlang;

internal sealed partial class ManagedRamFile
{
    private async ValueTask<Term> Read(Term port, Integer size)
    {
        if (!Signed(size)) return Error(F.Invalid);
        var command = Header(P.Read, (int)size.Value);
        Term result = await Command(port, command);
        if (result is TupleTerm { Items: [Atom { Name: F.Error }, Atom { Name: P.NoMemory }] })
        {
            _ = await RuntimeCall(Collect);
            result = await Command(port, command);
        }

        return Unpack(result, !size.Value.IsZero);
    }

    private async ValueTask<Term> ReadAt(Term port, Term at, Term count)
    {
        if (at is not Integer offset || count is not Integer size || size.Value.Sign < 0)
            return Error(F.Bad);
        if (!Signed(offset) || !Signed(size)) return Error(F.Invalid);

        return Unpack(await Command(port, Header(P.Pread, (int)offset.Value, (int)size.Value)), !size.Value.IsZero);
    }

    private async ValueTask<Term> WriteAt(Term port, Term at, Term data)
    {
        if (at is not Integer offset) return Error(F.Bad);
        if (!Signed(offset)) return Error(F.Invalid);

        return Written(await Command(port, new Cons(Header(P.Pwrite, (int)offset.Value), data)));
    }

    private async ValueTask<Term> ReadMany(Term port, Term operations)
    {
        var commands = new List<(BitString Command, bool CheckEof)>();
        while (operations is Cons cell)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (cell.Head is not TupleTerm { Items: [Integer offset, Integer size] } || size.Value.Sign < 0)
                return Error(F.Bad);
            if (!Signed(offset) || !Signed(size)) return Error(F.Invalid);
            commands.Add((Header(P.Pread, (int)offset.Value, (int)size.Value), !size.Value.IsZero));
            operations = cell.Tail;
        }
        if (operations is not Nil) return Error(F.Bad);
        var output = new List<Term>(commands.Count);
        foreach (var (command, checkEof) in commands)
        {
            var result = Unpack(await Command(port, command), checkEof);
            if (result is TupleTerm { Items: [Atom { Name: F.Ok }, var data] })
                output.Add(data);
            else if (result is Atom { Name: F.Eof })
                output.Add(result);
            else
                return result;
        }

        return Success(Cons.From(output));
    }

    private async ValueTask<Term> WriteMany(Term port, Term operations)
    {
        // Validate and encode the complete vector before sending its first
        // element. A driver error during execution preserves the earlier writes.
        var commands = new List<BitString>();
        while (operations is Cons cell)
        {
            if (cell.Head is not TupleTerm { Items: [Integer offset, var data] }) return Error(F.Bad);
            if (!Signed(offset)) return Error(Term.Tuple(Term.I(commands.Count), Term.A(F.Invalid)));
            try
            {
                commands.Add((BitString)await RuntimeCall(K.IolistToBinary, new Cons(Header(P.Pwrite, (int)offset.Value), data)));
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
            {
                return Error(error.Reason);
            }
            operations = cell.Tail;
        }
        if (operations is not Nil) return Error(F.Bad);
        for (int index = 0; index < commands.Count; index++)
        {
            Term result = await Command(port, commands[index]);
            if (result is TupleTerm { Items: [Atom { Name: F.Error }, var reason] })
                return reason is Atom { Name: F.Bad } ? result : Error(Term.Tuple(Term.I(index), reason));
        }

        return Ok;
    }
}
