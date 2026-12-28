// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed record DiskLogHalt(
    Term Buffer,
    Term Bytes,
    Term Size
)
{
    internal static bool IsRecord(Term term) => term is TupleTerm { Items: [Atom { Name: S.Halt }, _, _, _] };

    internal static DiskLogHalt Read(Term term)
    {
        if (term is not TupleTerm
            {
                Items: [Atom { Name: S.Halt },
                var fieldBuffer, var fieldBytes, var fieldSize]
            })
            throw new ErlangException(Term.Tuple(A(RawFileStateNames.BadRecord), term));

        return new DiskLogHalt(
            fieldBuffer,
            fieldBytes,
            fieldSize
        );
    }

    internal Term Encode() => Term.Tuple(
        A(S.Halt),
        Buffer,
        Bytes,
        Size
    );
}
