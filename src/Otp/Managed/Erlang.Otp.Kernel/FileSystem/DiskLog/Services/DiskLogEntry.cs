// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using K = Erlang.FileProtocol;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed record DiskLogEntry(
    Term Status,
    Term Name,
    Term BlockedBy,
    Term Users,
    Term File,
    Term Owners,
    Term Type,
    Term Format,
    Term Layout,
    Term Head,
    Term Mode,
    Term Size,
    Term Extra,
    Term Version
)
{
    internal static DiskLogEntry Create(
        DiskLogOptions arg,
        Term head,
        string layout,
        Term extra
    ) => new(
        A(K.Ok),
        arg.Name,
        A(D.None),
        I(0),
        arg.File,
        Nil.Value,
        arg.Type,
        arg.Format,
        A(layout),
        head,
        arg.Mode,
        arg.Size,
        extra,
        arg.Version
    );

    internal bool External => Format is Atom { Name: S.External };

    internal bool ReadOnly => Mode is Atom { Name: D.ReadOnly };

    internal bool IsHalt => Type is Atom { Name: S.Halt };

    internal bool IsWrap => Type is Atom { Name: D.Wrap };

    internal bool Blocked => Status is TupleTerm { Items: [Atom { Name: S.Blocked }, _] };

    internal bool Reject => Status is TupleTerm { Items: [Atom { Name: S.Blocked }, Atom { Name: D.False }] };

    internal static bool IsRecord(Term term) => term is TupleTerm { Items: [Atom { Name: S.Log }, _, _, _, _, _, _, _, _, _, _, _, _, _, _] };

    internal static DiskLogEntry Read(Term term)
    {
        if (term is not TupleTerm
            {
                Items: [Atom { Name: S.Log },
                var fieldStatus, var fieldName, var fieldBlockedBy, var fieldUsers,
                var fieldFile, var fieldOwners, var fieldType, var fieldFormat,
                var fieldLayout, var fieldHead, var fieldMode, var fieldSize,
                var fieldExtra, var fieldVersion]
            })
            throw new ErlangException(Term.Tuple(A(RawFileStateNames.BadRecord), term));

        return new DiskLogEntry(
            fieldStatus,
            fieldName,
            fieldBlockedBy,
            fieldUsers,
            fieldFile,
            fieldOwners,
            fieldType,
            fieldFormat,
            fieldLayout,
            fieldHead,
            fieldMode,
            fieldSize,
            fieldExtra,
            fieldVersion
        );
    }

    internal Term Encode() => Term.Tuple(
        A(S.Log),
        Status,
        Name,
        BlockedBy,
        Users,
        File,
        Owners,
        Type,
        Format,
        Layout,
        Head,
        Mode,
        Size,
        Extra,
        Version
    );
}
