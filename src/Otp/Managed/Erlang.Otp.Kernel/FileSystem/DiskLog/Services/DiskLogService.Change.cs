// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    private async ValueTask<Term> ChangeSize(DiskLogEntry log, Term size)
    {
        Term extra;
        if (log.IsHalt)
        {
            var halt = DiskLogHalt.Read(log.Extra);
            if (size is not Atom { Name: K.Infinity } && Value(halt.Bytes) > Value(size)) return T(A(S.Big), halt.Bytes);
            extra = (halt with { Size = size }).Encode();
        }
        else if (log.IsWrap)
            extra = Require(await Store(
                D.ChangeSizeWrap,
                log.Extra,
                size,
                log.Version
            ));
        else
            extra = Require(await Store(D.ChangeSizeRotate, log.Extra, size));
        ClearFull();
        Save(log with { Extra = extra });

        return Ok;
    }

    private async ValueTask<Term> Advance(DiskLogEntry log)
    {
        var result = await Store(log.External ? D.MfExtInc : D.MfIntInc, log.Extra, log.Head);

        return result switch
        {
            TupleTerm { Items: [Atom { Name: K.Ok }, var handle, var lost] }
                => T(Ok, (log with { Extra = handle }).Encode(), lost),
            TupleTerm { Items: [Atom { Name: K.Error }, var error, var handle] }
                => T(A(K.Error), error, (log with { Extra = handle }).Encode()),
            _ => throw Choice(result)
        };
    }

    private async ValueTask<Term> Truncate(DiskLogEntry log, Term head)
    {
        if (log.IsHalt) return await TruncateHalt(log, head);
        if (log.IsWrap)
        {
            var (bytes, files) = Pair(await Store(D.GetWrapSize, log.Extra));
            var resized = await ChangeSize(log, T(bytes, I(1)));
            if (!IsOk(resized)) throw Match(resized);
            var next = Current with { Head = head };
            // Advance twice in a temporary one-file ring. The first pass removes
            // the older members. The second replaces the current member.
            for (int pass = 0; pass < 2; pass++)
            {
                var moved = await Advance(next);
                next = moved switch
                {
                    TupleTerm { Items: [Atom { Name: K.Ok }, var updated, _] } => DiskLogEntry.Read(updated),
                    TupleTerm { Items: [Atom { Name: K.Error }, var error, _] }
                        => throw new ErlangException(error, ErlangExceptionClasses.Throw),
                    _ => throw Choice(moved)
                };
            }
            var handle = DiskLogWrap.Read(next.Extra) with { Full = 0, PreviousFull = 0 };

            return await ChangeSize(next with { Extra = handle.Encode(), Head = log.Head }, T(bytes, files));
        }
        if (!head.Equals(None)) throw Clause();
        var rotated = await Store(D.DoRotate, log.Extra, log.Head);
        var rotation = DiskLogRotation.Read(rotated);
        _ = await Store(
            D.RemoveFiles,
            A(D.Rotate),
            rotation.Name,
            I(0),
            rotation.MaxFiles
        );
        Save(log with { Extra = rotated });

        return Ok;
    }

    private async ValueTask<Term> TruncateHalt(DiskLogEntry log, Term head)
    {
        var halt = DiskLogHalt.Read(log.Extra);
        var (status, buffer) = Pair(log.External
            ? await Store(
                D.TruncateAt,
                halt.Buffer,
                log.File,
                A(D.Begin)
            )
            : await Store(
                D.Truncate,
                halt.Buffer,
                log.File,
                head
            ));
        if (log.External && IsOk(status) && !head.Equals(None))
        {
            var bytes = Require(head);
            (status, buffer) = Pair(await Store(
                D.Fwrite,
                buffer,
                log.File,
                bytes,
                await Runtime(S.ByteSize, bytes)
            ));
        }
        var position = await Store(
            D.Position,
            buffer,
            log.File,
            A(D.Current)
        );
        switch (position)
        {
            case TupleTerm { Items: [Atom { Name: K.Ok }, var cache, var size] }:
                halt = halt with { Buffer = cache, Bytes = IsOk(status) ? size : halt.Bytes };
                break;
            case TupleTerm { Items: [var error, var cache] }:
                status = error;
                halt = halt with { Buffer = cache };
                break;
            default:
                throw Choice(position);
        }
        Save(log with { Extra = halt.Encode() });

        return status;
    }

    private async ValueTask<Term> Rename(DiskLogEntry log, Term destination)
    {
        async ValueTask<Term> Move(Term source, Term target)
        {
            var result = await File(F.Rename, source, target);

            return result switch
            {
                Atom { Name: K.Ok } => result,
                TupleTerm { Items: [Atom { Name: K.Error }, var reason] } => Error(T(A(D.FileError), target, reason)),
                _ => throw Clause()
            };
        }

        if (log.IsHalt) return await Move(log.File, destination);
        var extensions = new List<Term>();
        if (log.IsWrap)
        {
            var index = await Store(D.ReadIndexFile, log.File);
            if (index is not TupleTerm { Items: [_, _, _, var count] }) throw Match(index);
            extensions.Add(Term.String(D.Index));
            extensions.Add(Term.String(D.Size));
            for (var i = BigInteger.One; i <= Value(count); i++) extensions.Add(Number(i));
        }
        else
        {
            var (_, files) = Pair(await Store(D.GetRotateSize, log.Extra));
            _ = await Store(D.RotateFiles, DiskLogRotation.Read(log.Extra).Name, files);
            for (var i = Value(files) - 1; i >= 0; i--)
                extensions.Add(Term.String(i.ToString(System.Globalization.CultureInfo.InvariantCulture) + D.Archive));
        }

        ValueTask<Term> Member(Term file, Term suffix)
            => Lists(D.Concat, Term.List(file, Term.String(D.Dot), suffix));

        var existing = new List<Term>();
        foreach (var suffix in extensions)
        {
            var stat = await File(D.ReadInfo, await Member(log.File, suffix));
            if (stat is TupleTerm { Items: [Atom { Name: K.Ok }, _] }) existing.Add(suffix);
        }
        Term status = Ok;
        foreach (var suffix in existing)
        {
            var moved = await Move(await Member(log.File, suffix), await Member(destination, suffix));
            if (!IsOk(moved)) status = moved;
        }

        return status;
    }
}
