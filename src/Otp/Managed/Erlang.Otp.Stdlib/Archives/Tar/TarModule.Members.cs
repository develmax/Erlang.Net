// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule
{
    private sealed class Member(Reader reader, Header header, List<Extent>? extents)
    {
        internal Reader Device => reader;
        internal Header Header { get; } = header;
        internal List<Extent>? Extents => extents;
        internal int Next { get; set; }

        // A PAX size override changes the header returned to the caller.
        // OTP creates the underlying file reader before merging that override.
        internal BigInteger Size { get; } = header.Size;

        internal BigInteger Position { get; set; }
        internal BigInteger Remaining => Size - Position;
    }

    private async ValueTask<Term> MemberRead(Member member, BigInteger count)
    {
        if (member.Extents != null) return await ReadSparse(member, count, false);
        var bytes = BigInteger.Min(member.Remaining, count);
        var result = await Read(member.Device, new Integer(bytes));
        if (result is TupleTerm { Items: [Atom { Name: F.Ok }, BitString] })
            member.Position += bytes;

        return result;
    }

    private async ValueTask<Term> ReadSparse(Member member, BigInteger count, bool discard)
    {
        using var output = discard ? null : new MemoryStream();
        var extents = member.Extents!;
        while (!count.IsZero)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (member.Next < extents.Count && extents[member.Next].Length.IsZero)
            {
                member.Next++;
                continue;
            }
            var end = member.Next < extents.Count ? extents[member.Next].Offset : member.Size;
            if (member.Position < end)
            {
                var hole = BigInteger.Min(count, end - member.Position);
                if (hole.Sign < 0) throw new ErlangException(N.BadArg);
                if (output != null)
                {
                    if (hole > MaxMemory - output.Length) throw new ErlangException(N.SystemLimit);
                    output.SetLength(output.Length + (long)hole);
                    output.Position = output.Length;
                }
                member.Position += hole;
                count -= hole;
                continue;
            }
            if (member.Next == extents.Count) break;

            var last = extents[member.Next].End;
            var size = BigInteger.Min(last - member.Position, count);
            var result = await Read(member.Device, new Integer(size));
            if (result is not TupleTerm { Items: [Atom { Name: F.Ok }, BitString bytes] }) return result;
            if (output != null)
            {
                if (bytes.ByteLength > MaxMemory - output.Length) throw new ErlangException(N.SystemLimit);
                output.Write(bytes.ByteSpan);
            }
            member.Position += bytes.ByteLength;
            count -= bytes.ByteLength;
            if (member.Position == last) member.Next++;
        }

        return Success(output == null ? new BitString([]) : new BitString(output.GetBuffer().AsSpan(0, (int)output.Length)));
    }

    private async ValueTask Skip(Member member)
    {
        if (member.Extents != null)
        {
            var response = await ReadSparse(member, member.Remaining, true);
            if (response is not TupleTerm { Items: [Atom { Name: F.Ok }, BitString] }) throw Throw(response);

            return;
        }

        var position = Number(member.Device.Position) + member.Remaining + Padding(member.Size);
        using var frame = Frame(N.SkipFile, 1, 2076);
        var result = await Position(member.Device, new Integer(position));
        if (result is not TupleTerm { Items: [Atom { Name: F.Ok }, _] }) throw Throw(result);
        member.Position = member.Size;
    }

    private async ValueTask Align(Reader reader)
    {
        if (reader.Position is not Integer current || current.Value % BlockSize <= 0) return;
        var position = current.Value + Padding(current.Value + BlockSize);
        using var frame = Frame(N.SkipUnread, 1, 2102);
        var result = await Position(reader, new Integer(position));
        if (result is not TupleTerm { Items: [Atom { Name: F.Ok }, _] }) throw Throw(result);
    }
}
