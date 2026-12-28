// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;

namespace Erlang;

// The shared record is part of the Erlang protocol. Keep descriptor state and
// every accounting field in the tuple, including the pending shrink operation.
internal sealed record DiskLogWrap(
    Term Name,
    BigInteger MaxBytes,
    Term MaxFiles,
    BigInteger Bytes,
    BigInteger Current,
    DiskLogBuffer Buffer,
    Term File,
    BigInteger Items,
    BigInteger PreviousItems,
    BigInteger First,
    BigInteger Full,
    BigInteger PreviousFull
)
{
    internal static bool IsWrap(Term value)
        => value is TupleTerm { Items: [Atom { Name: D.Handle }, _, _, _, _, _, _, _, _, _, _, _, _] };

    internal static DiskLogWrap Read(Term term)
    {
        if (term is not TupleTerm
            {
                Items: [Atom { Name: D.Handle }, var name, Integer maxBytes, var maxFiles, Integer bytes,
            Integer current, var buffer, var file, Integer items, Integer previous, Integer first, Integer full, Integer previousFull]
            })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return new DiskLogWrap(
            name,
            maxBytes.Value,
            maxFiles,
            bytes.Value,
            current.Value,
            DiskLogBuffer.Read(buffer),
            file,
            items.Value,
            previous.Value,
            first.Value,
            full.Value,
            previousFull.Value
        );
    }

    internal Term Encode() => Term.Tuple(
        Term.A(D.Handle),
        Name,
        new Integer(MaxBytes),
        MaxFiles,
        new Integer(Bytes),
        new Integer(Current),
        Buffer.Encode(),
        File,
        new Integer(Items),
        new Integer(PreviousItems),
        new Integer(First),
        new Integer(Full),
        new Integer(PreviousFull)
    );
}
