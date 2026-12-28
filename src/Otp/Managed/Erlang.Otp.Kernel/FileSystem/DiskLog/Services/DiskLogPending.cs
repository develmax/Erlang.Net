// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed record DiskLogPending(
    Term Name,
    Term Pid,
    Term Request,
    Term From,
    Term Attach,
    Term Clients
)
{
    internal static bool IsRecord(Term term) => term is TupleTerm { Items: [Atom { Name: S.Pending }, _, _, _, _, _, _] };

    internal static DiskLogPending Read(Term term)
    {
        if (term is not TupleTerm
            {
                Items: [Atom { Name: S.Pending },
                var fieldName, var fieldPid, var fieldRequest, var fieldFrom,
                var fieldAttach, var fieldClients]
            })
            throw new ErlangException(Term.Tuple(A(RawFileStateNames.BadRecord), term));

        return new DiskLogPending(
            fieldName,
            fieldPid,
            fieldRequest,
            fieldFrom,
            fieldAttach,
            fieldClients
        );
    }

    internal Term Encode() => Term.Tuple(
        A(S.Pending),
        Name,
        Pid,
        Request,
        From,
        Attach,
        Clients
    );
}
