// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/kernel/src/raw_file_io_delayed.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.DelayedFileNames;
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;
using B = Erlang.PrimBufferBuiltinNames;

namespace Erlang;

internal sealed partial class RawFileIoDelayed
{
    private async ValueTask<Term> HandleEvent(Term kind, Term message, Term data)
    {
        if (kind is Atom { Name: Info })
        {
            if (message is TupleTerm { Items: [Atom { Name: TimedOut }, var token] }
                && token.Equals(Lookup(data, Secret)))
            {
                var flush = await Flush(data, true);
                if (flush is Atom { Name: B.LockBusy })
                    _ = await Gen(Cast, context.Self, Term.A(Reset));

                return Term.Tuple(Term.A(KeepState), Updated(data, TimerKey, Term.A(None)), Nil.Value);
            }
            if (message is TupleTerm { Items: [Atom { Name: FileProtocol.Down }, var monitor, Atom { Name: FileProtocol.Process }, _, var reason] }
                && monitor.Equals(Lookup(data, FileProtocol.Monitor)))
            {
                // OTP tests the literal reason kill. An untrappable exit signal
                // normally produces killed in DOWN, which still attempts a flush.
                if (reason is not Atom { Name: Kill }) _ = await Flush(data, true);

                return Term.Tuple(Term.A(Stop), Term.A(Shutdown));
            }

            return Term.A(KeepData);
        }
        if (kind is TupleTerm { Items: [Atom { Name: FileProtocol.Call }, var from] })
        {
            if (from is not TupleTerm { Items: [var owner, _] } || !owner.Equals(Lookup(data, F.Owner)))
                return Term.Tuple(Term.A(Shutdown), Term.A(ProtocolViolation));
            if (message is Atom { Name: Wait })
                return Term.Tuple(Term.A(KeepData), Replies(from, Term.A(F.Ok)));
            bool sync = message is Atom { Name: Synchronous };
            bool close = message is Cons { Head: Atom { Name: F.Close }, Tail: Nil };
            if (sync) await CancelTimer(data);

            var result = await Flush(data, false);
            if (!sync && result is Atom { Name: F.Ok })
                result = await Dispatch(data, message);

            return close ? StopWithReply(from, result)
                : Term.Tuple(Term.A(KeepData), Replies(from, result));
        }
        if (kind is Atom { Name: Cast })
        {
            if (message is not Atom { Name: Reset } || Lookup(data, Time) is not { } delay || Lookup(data, Secret) is not { } token)
                return Term.Tuple(Term.A(KeepData), Nil.Value);
            await CancelTimer(data);
            var timer = await Call(
                FileProtocol.Erlang,
                SendAfter,
                delay,
                context.Self,
                Term.Tuple(Term.A(TimedOut), token)
            );

            return Term.Tuple(Term.A(KeepState), Updated(data, TimerKey, timer), Nil.Value);
        }
        throw new ErlangException(ErlangErrorReasons.FunctionClause);
    }

    private async ValueTask CancelTimer(Term data)
    {
        var timer = Lookup(data, TimerKey) ?? throw new ErlangException(ErlangErrorReasons.FunctionClause);
        if (timer is not Atom { Name: None })
            _ = await Call(
                FileProtocol.Erlang,
                DelayedFileNames.CancelTimer,
                timer,
                Term.List(Term.Tuple(Term.A(Async), Term.A(FileProtocol.True)))
            );
    }

    private async ValueTask<Term> Flush(Term data, bool nonblocking)
    {
        if (Lookup(data, BufferKey) is not { } buffer || Lookup(data, F.Handle) is not { } descriptor)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        var locked = await Prim(B.Lock, buffer);
        if (locked is not Atom { Name: B.LockAcquired })
        {
            if (nonblocking && locked is Atom { Name: B.LockBusy }) return locked;
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), locked));
        }
        var size = (Integer)await Prim(B.Size, buffer);
        Term result = Term.A(F.Ok);
        if (size.Value.Sign > 0)
        {
            var vector = await Prim(F.ReadVector, buffer, size);
            result = await Device(descriptor, F.Write, [vector]);
        }
        _ = await Prim(B.Unlock, buffer);

        return nonblocking ? Term.A(F.Ok) : result;
    }
}
