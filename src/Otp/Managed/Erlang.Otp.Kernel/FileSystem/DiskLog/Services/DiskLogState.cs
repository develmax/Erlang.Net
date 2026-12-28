// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using K = Erlang.FileProtocol;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed record DiskLogState(
    Term Queue,
    Term Messages,
    Term Parent,
    Term Server,
    Term Count,
    Term Args,
    Term Error,
    Term Cache
)
{
    internal static DiskLogState Create(Term parent, Term server) => new(
        Nil.Value,
        Nil.Value,
        parent,
        server,
        I(0),
        A(D.Undefined),
        A(K.Ok),
        A(K.Ok)
    );

    internal static bool IsRecord(Term term) => term is TupleTerm { Items: [Atom { Name: S.State }, _, _, _, _, _, _, _, _] };

    internal static DiskLogState Read(Term term)
    {
        if (term is not TupleTerm
            {
                Items: [Atom { Name: S.State },
                var fieldQueue, var fieldMessages, var fieldParent, var fieldServer,
                var fieldCount, var fieldArgs, var fieldError, var fieldCache]
            })
            throw new ErlangException(Term.Tuple(A(RawFileStateNames.BadRecord), term));

        return new DiskLogState(
            fieldQueue,
            fieldMessages,
            fieldParent,
            fieldServer,
            fieldCount,
            fieldArgs,
            fieldError,
            fieldCache
        );
    }

    internal Term Encode() => Term.Tuple(
        A(S.State),
        Queue,
        Messages,
        Parent,
        Server,
        Count,
        Args,
        Error,
        Cache
    );
}
