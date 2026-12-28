// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using System.Numerics;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using D = Erlang.DiskLogStorageNames;
using H = Erlang.DiskLogLayout;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogStorage
{
    private async ValueTask<Term> Repair(Term input, Term name)
    {
        var fileSize = await FileSize(name);
        await Report(D.Repairing, name);
        var temporary = await Extension(name, D.Temporary);
        bool inputOpen = true;
        DiskLogBuffer? output = null;
        bool temporaryOwned = false;
        try
        {
            var opened = Matched(await Create(temporary, A(D.None), true));
            if (opened is not TupleTerm { Items: [_, var state, _, _] }) throw Match(opened);
            temporaryOwned = true;
            output = DiskLogBuffer.Read(state);
            BigInteger count = 0;
            BigInteger bad = 0;
            byte[] pending = [];
            long request = H.ChunkBytes;
            while (true)
            {
                var response = await ReadWindow(input, null, request);
                if (response is Atom { Name: K.Eof })
                {
                    bad += pending.Length;
                    break;
                }
                if (IsError(response)) throw Throw(FileError(name, response));
                var part = (BitString)Matched(response);
                if (part.ByteLength > DiskLogLimits.BinaryBytes - pending.Length)
                    throw new ErlangException(ErlangErrorReasons.SystemLimit);
                byte[] block = new byte[pending.Length + part.ByteLength];
                pending.CopyTo(block, 0);
                part.ByteSpan.CopyTo(block.AsSpan(pending.Length));
                var (start, next, accepted, discarded) = await RecoverBlock(block, fileSize);
                pending = block.AsSpan(start).ToArray();
                request = next;
                count += accepted.Count;
                bad += discarded;
                var (bytes, size) = await Format(Cons.From(accepted));
                var (result, flushed) = await Append(
                    output.Value,
                    temporary,
                    bytes,
                    size
                );
                output = flushed;
                if (result is TupleTerm { Items: [Atom { Name: K.Error }, TupleTerm { Items: [_, _, var reason] }] })
                    throw Throw(FileError(name, Error(reason)));
            }
            _ = await File(F.Close, input);
            inputOpen = false;
            var closing = output.Value;
            output = null;
            var closed = await CloseCaught(closing, temporary, false);
            if (!IsOk(closed)) throw Throw(closed);
            var renamed = await File(F.Rename, temporary, name);
            if (!IsOk(renamed)) throw Throw(FileError(name, renamed));
            temporaryOwned = false;
            var descriptor = await OpenRequired(name);
            var written = await Seek(descriptor, name, A(K.Eof));

            return T(
                A(D.Repaired),
                new DiskLogBuffer(descriptor).Encode(),
                Number(count),
                Number(bad),
                Number(written)
            );
        }
        finally
        {
            if (inputOpen) _ = await File(F.Close, input);
            if (output is DiskLogBuffer cache) _ = await CloseCaught(cache, temporary, false);
            if (temporaryOwned) _ = await File(F.Delete, temporary);
        }
    }

    private async ValueTask<(int Start, long Next, List<Term> Accepted, long Bad)> RecoverBlock(
        byte[] data, BigInteger fileSize)
    {
        var accepted = new List<Term>();
        int offset = 0;
        long bad = 0;
        while (data.Length - offset >= H.EntryPrefix)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            uint size = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset));
            uint magic = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset + H.Word));
            bool check = magic == H.Magic && size >= H.CheckedEntry;
            int payload = offset + H.EntryPrefix;
            if (magic != H.Magic && (magic != H.OldMagic || size > fileSize)
                || check && data.Length - payload >= H.DigestLength && !await ValidSize(data, offset))
            {
                offset++;
                bad++;
                continue;
            }
            long needed = (long)size + (check ? H.DigestLength : 0) - (data.Length - payload);
            if (needed > 0) return (offset, needed, accepted, bad);
            if (check) payload += H.DigestLength;
            var candidate = new BitString(data.AsSpan(payload, (int)size));
            bool valid;
            try
            {
                valid = await Runtime(D.Deserialize, candidate) is not TupleTerm { Items: [Atom { Name: D.Exit }, _] };
            }
            catch (ErlangException)
            {
                valid = false;
            }
            if (!valid && !check)
            {
                offset++;
                bad++;
                continue;
            }
            if (valid) accepted.Add(candidate);
            else bad += size;
            offset = payload + (int)size;
        }

        return (offset, H.ChunkBytes, accepted, bad);
    }
}
