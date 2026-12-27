// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/raw_file_io_{compressed,deflate,inflate}.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.CompressedFileNames;
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;
using B = Erlang.PrimBufferBuiltinNames;
using Z = Erlang.ZlibNames;

namespace Erlang;

internal sealed partial class RawFileIoCompressed
{
    private async ValueTask<Term> Initialize(Term input)
    {
        if (input is not TupleTerm { Items: [var owner, var secret, Cons { Head: var option, Tail: Nil }] })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        if (option is TupleTerm { Items: [Atom { Name: Zstd }, _] })
            throw new NotSupportedException(ZstdUnavailable);
        if (option is not Atom { Name: Format or FirstMember } mode || mode.Name == FirstMember && module == F.Deflate)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        var monitor = await Call(
            FileProtocol.Erlang,
            FileProtocol.Monitor,
            Term.A(FileProtocol.Process),
            owner
        );
        var stream = await Call(Z.Module, Z.Open);
        var fields = new Dictionary<Term, Term>
        {
            [Term.A(F.Owner)] = owner,
            [Term.A(FileProtocol.Monitor)] = monitor,
            [Term.A(Secret)] = secret,
            [Term.A(F.Seek)] = Term.I(0)
        };
        var bits = Term.I(ZlibFormat.GzipWindow);
        if (module == F.Deflate)
        {
            RequireOk(await Call(
                Z.Module,
                Z.DeflateInit,
                stream,
                Term.A(Z.DefaultLevel),
                Term.A(Z.Method),
                bits,
                Term.I(ZlibFormat.DefaultMemory),
                Term.A(Z.DefaultStrategy)
            ));
            fields[Term.A(Z.Deflate)] = Function(
                DeflateFun,
                DeflateIndex,
                1,
                stream
            );
            fields[Term.A(Flush)] = Function(
                FlushFun,
                FlushIndex,
                0,
                stream
            );
        }
        else
        {
            RequireOk(await Call(
                Z.Module,
                Z.InflateInit,
                stream,
                bits,
                Term.A(mode.Name == FirstMember ? Z.Cut : Z.Reset)
            ));
            fields[Term.A(Choose)] = Function(ChooseFun, ChooseIndex, 1);
            fields[Term.A(BufferKey)] = await Prim(B.New);
            fields[Term.A(Z.Inflate)] = Function(
                InflateFun,
                InflateIndex,
                1,
                stream
            );
            fields[Term.A(ResetCodec)] = Function(
                ResetFun,
                ResetIndex,
                0,
                stream
            );
        }

        return Term.Tuple(Term.A(F.Ok), Term.A(Opening), new MapTerm(fields));
    }

    private static void RequireOk(Term value)
    {
        if (value is not Atom { Name: F.Ok })
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), value));
    }

    protected override async ValueTask<Term> Accept(Term from, Term handle, Term data)
    {
        var state = module == F.Deflate ? Term.A(Opened) : await Apply(Get(data, Choose), handle);

        return Term.Tuple(
            Term.A(NextState),
            state,
            Updated(data, F.Handle, handle),
            Replies(from, Term.A(F.Ok))
        );
    }

    private async ValueTask<Term> HandleEvent(
        string state,
        Term kind,
        Term command,
        Term data
    )
    {
        if (kind is Atom { Name: Info } && command is TupleTerm
            { Items: [Atom { Name: FileProtocol.Down }, var monitor, Atom { Name: FileProtocol.Process }, _, var reason] }
            && monitor.Equals(Lookup(data, FileProtocol.Monitor)))
        {
            // OTP checks the literal kill reason. The killed reason produced
            // by an external exit(Pid, kill) still writes the final trailer.
            if (state == Opened && reason is not Atom { Name: Kill }) _ = await Finish(data);

            return Term.Tuple(Term.A(Stop), Term.A(Shutdown));
        }
        if (kind is not TupleTerm { Items: [Atom { Name: FileProtocol.Call }, var from] }) return Term.A(KeepData);
        if (from is not TupleTerm { Items: [var owner, _] } || !owner.Equals(Lookup(data, F.Owner)))
            return Term.Tuple(Term.A(Shutdown), Term.A(ProtocolViolation));
        if (command is Cons { Head: Atom { Name: F.Close }, Tail: Nil })
        {
            var result = state == Opened ? await Finish(data) : Term.A(F.Ok);
            if (result is Atom { Name: F.Ok }) result = await Device(Get(data, F.Handle), F.Close, []);

            return StopWithReply(from, result);
        }
        if (state == Passthrough)
        {
            if (command is not Cons) return Term.Tuple(Term.A(Shutdown), Term.A(ProtocolViolation));

            return Term.Tuple(Term.A(KeepData), Replies(from, await Dispatch(data, command)));
        }

        var (next, response) = await Execute(state, command, data);

        return next == null ? Term.Tuple(Term.A(KeepData), Replies(from, response))
            : Term.Tuple(Term.A(KeepState), next, Replies(from, response));
    }
}
