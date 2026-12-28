// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server,wrap_log_reader}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using H = Erlang.DiskLogLayout;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogRead
{
    private ValueTask<Term> Reverse(Term entries) => Call(ListModuleNames.Module, ListModuleNames.Reverse, entries);

    private async ValueTask<Term> Binaries(Term reply) => reply switch
    {
        TupleTerm { Items: [var c, var entries] } when Continuation(c) => T(c, await Reverse(entries)),
        TupleTerm { Items: [var c, var entries, var bad] } when Continuation(c) => T(c, await Reverse(entries), bad),
        _ => reply
    };

    private async ValueTask<Term> Decode(Term reply, Term log)
    {
        if (reply is not TupleTerm result || result.Items is not [TupleTerm continuation, var bins, ..]
            || result.Items.Count > 3 || !Continuation(continuation))
            return reply;

        bool readOnly = result.Items.Count == 3;
        Term bad = readOnly ? result.Items[2] : I(0);
        Term terms = Nil.Value;
        try
        {
            // disk_log_1 passes the list in reverse order. Preserve the source
            // decoding order even when a later step has to recover a prefix.
            Term entries = bins;
            while (entries is Cons cell)
            {
                terms = new Cons(await Runtime(D.Deserialize, cell.Head), terms);
                entries = cell.Tail;
            }
            if (entries is not Nil) throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }
        catch (ErlangException ex) when (ex.ExceptionClass != ErlangExceptionClasses.Throw)
        {
            return await Recover(
                await Reverse(bins),
                readOnly,
                log,
                continuation,
                bad
            );
        }
        if (bad.CompareTo(I(0)) > 0) return T(continuation, terms, bad);
        if (bad is Integer { Value.IsZero: true }) return T(continuation, terms);

        throw Choice(terms);
    }

    private async ValueTask<Term> Recover(
        Term entries,
        bool readOnly,
        Term log,
        TupleTerm continuation,
        Term bad
    )
    {
        Term terms = Nil.Value;
        while (entries is Cons cell)
        {
            Term entry;
            try
            {
                entry = await Runtime(D.Deserialize, cell.Head);
            }
            catch (ErlangException ex)
            {
                entry = ex.ExceptionClass == ErlangExceptionClasses.Throw ? ex.Reason : T(A(D.Exit), ex.Reason);
            }
            // The source uses catch binary_to_term/1, so a decoded EXIT pair
            // is indistinguishable from a conversion error in this second pass.
            if (entry is TupleTerm { Items: [Atom { Name: D.Exit }, _] })
            {
                var position = continuation.Items[2];
                if (!readOnly) return await Corrupt(log, position);
                BigInteger reread = 0;
                foreach (var following in Cons.Items(cell.Tail))
                {
                    context.Cancellation.ThrowIfCancellationRequested();
                    reread += EntrySize(following) + H.EntryPrefix;
                }
                Term next = position switch
                {
                    Integer cursor => new Integer(cursor.Value - reread),
                    TupleTerm { Items: [var number, var cursor] } => T(number,
                        ErlangOperatorValues.Binary(
                            ErlangOperators.Minus,
                            cursor,
                            new Integer(reread),
                            context
                        )),
                    _ => throw Choice(position)
                };
                var discarded = ErlangOperatorValues.Binary(
                    ErlangOperators.Plus,
                    bad,
                    I(EntrySize(cell.Head)),
                    context
                );
                var updated = T(
                    A(D.Continuation),
                    continuation.Items[1],
                    next,
                    Nil.Value
                );

                return T(updated, await Reverse(terms), discarded);
            }
            terms = new Cons(entry, terms);
            entries = cell.Tail;
        }
        throw new ErlangException(ErlangErrorReasons.FunctionClause);
    }

    private static int EntrySize(Term term) => term is BitString bytes
        ? bytes.ByteLength
        : throw new ErlangException(ErlangErrorReasons.BadArgument);

    private async ValueTask<Term> Corrupt(Term log, Term position)
    {
        var info = await Request(log, A(N.Info));
        var result = await Call(
            ListModuleNames.Module,
            ListModuleNames.KeySearch,
            A(N.File),
            I(1),
            info
        );
        if (result is not TupleTerm { Items: [Atom { Name: N.Pair }, TupleTerm { Items: [Atom { Name: N.File }, var name] }] })
            throw new ErlangException(T(A(ErlangErrorReasons.BadMatch), result));
        Term path = position switch
        {
            Integer => name,
            TupleTerm { Items: [var number, _] } => await Extension(name, number),
            _ => throw Choice(position)
        };

        return Failure(D.Corrupt, path);
    }
}
