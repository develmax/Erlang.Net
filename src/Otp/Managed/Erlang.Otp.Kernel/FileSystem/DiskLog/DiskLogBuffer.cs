// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;

namespace Erlang;

internal readonly record struct DiskLogBuffer(Term Descriptor, BigInteger Size, Term Pending)
{
    internal DiskLogBuffer(Term descriptor) : this(descriptor, BigInteger.Zero, Nil.Value) { }

    internal static bool IsBuffer(Term term)
        => term is TupleTerm { Items: [Atom { Name: D.Cache }, _, _, _] };

    internal static DiskLogBuffer Read(Term term)
        => term is TupleTerm { Items: [Atom { Name: D.Cache }, var descriptor, Integer size, var bytes] }
            ? new(descriptor, size.Value, bytes)
            : throw new ErlangException(ErlangErrorReasons.FunctionClause);

    internal Term Encode() => Term.Tuple(
        Term.A(D.Cache),
        Descriptor,
        new Integer(Size),
        Pending
    );
}
