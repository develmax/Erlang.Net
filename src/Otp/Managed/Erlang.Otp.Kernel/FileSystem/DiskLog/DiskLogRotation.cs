// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;

namespace Erlang;

internal sealed record DiskLogRotation(
    Term Name,
    DiskLogBuffer Buffer,
    Term Inode,
    Term FileCheck,
    BigInteger MaxBytes,
    Term MaxFiles,
    BigInteger Bytes,
    BigInteger First,
    Term Compress
)
{
    internal static bool IsRotation(Term value)
        => value is TupleTerm { Items: [Atom { Name: D.Rotation }, _, _, _, _, _, _, _, _, _] };

    internal static DiskLogRotation Read(Term term)
    {
        if (term is not TupleTerm
            {
                Items: [Atom { Name: D.Rotation }, var name, var buffer, var inode, var check,
            Integer maxBytes, var maxFiles, Integer bytes, Integer first, var compress]
            })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return new DiskLogRotation(
            name,
            DiskLogBuffer.Read(buffer),
            inode,
            check,
            maxBytes.Value,
            maxFiles,
            bytes.Value,
            first.Value,
            compress
        );
    }

    internal Term Encode() => Term.Tuple(
        Term.A(D.Rotation),
        Name,
        Buffer.Encode(),
        Inode,
        FileCheck,
        new Integer(MaxBytes),
        MaxFiles,
        new Integer(Bytes),
        new Integer(First),
        Compress
    );
}
