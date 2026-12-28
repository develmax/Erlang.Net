// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using D = Erlang.DiskLogStorageNames;
using K = Erlang.FileProtocol;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed record DiskLogOptions(
    Term Name,
    Term Version,
    Term File,
    Term Repair,
    Term Size,
    Term OldSize,
    Term Type,
    Term Format,
    Term LinkTo,
    Term Head,
    Term Mode,
    Term Notify,
    Term Quiet,
    Term Options
)
{
    internal static DiskLogOptions Create(Pid pid, Term options) => new(
        I(0),
        A(D.Undefined),
        A(D.None),
        A(K.True),
        A(K.Infinity),
        A(K.Infinity),
        A(S.Halt),
        A(S.Internal),
        pid,
        A(D.None),
        A(K.ReadWrite),
        A(D.False),
        A(D.False),
        options
    );

    internal static bool IsRecord(Term term) => term is TupleTerm { Items: [Atom { Name: S.Arg }, _, _, _, _, _, _, _, _, _, _, _, _, _, _] };

    internal static DiskLogOptions Read(Term term)
    {
        if (term is not TupleTerm
            {
                Items: [Atom { Name: S.Arg },
                var fieldName, var fieldVersion, var fieldFile, var fieldRepair,
                var fieldSize, var fieldOldSize, var fieldType, var fieldFormat,
                var fieldLinkTo, var fieldHead, var fieldMode, var fieldNotify,
                var fieldQuiet, var fieldOptions]
            })
            throw new ErlangException(Term.Tuple(A(RawFileStateNames.BadRecord), term));

        return new DiskLogOptions(
            fieldName,
            fieldVersion,
            fieldFile,
            fieldRepair,
            fieldSize,
            fieldOldSize,
            fieldType,
            fieldFormat,
            fieldLinkTo,
            fieldHead,
            fieldMode,
            fieldNotify,
            fieldQuiet,
            fieldOptions
        );
    }

    internal Term Encode() => Term.Tuple(
        A(S.Arg),
        Name,
        Version,
        File,
        Repair,
        Size,
        OldSize,
        Type,
        Format,
        LinkTo,
        Head,
        Mode,
        Notify,
        Quiet,
        Options
    );
}
