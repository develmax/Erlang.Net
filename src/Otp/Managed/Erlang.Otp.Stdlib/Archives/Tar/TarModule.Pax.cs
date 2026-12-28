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
    private async ValueTask ReadExtension(Member member, SortedDictionary<string, Term> attributes)
    {
        bool pax = member.Header.Type == ExtendedType;
        if (member.Size.IsZero)
        {
            if (!pax) throw Clause(N.ParseString, 1778, Nil.Value);

            return;
        }

        using var frame = Frame(pax ? N.ParsePax : N.RealName, 1, pax ? 2022 : 2058);
        var value = await Read(member.Device, new Integer(member.Size));
        if (IsError(value)) throw Throw(value);
        if (value is not TupleTerm { Items: [Atom { Name: F.Ok }, BitString data] }) throw Choice(value);
        if (pax)
            ParseRecords(attributes, data.ByteSpan);
        else
            attributes[member.Header.Type == LongNameType ? N.Path : N.LinkPath] = await ParseString(data.ByteSpan);
    }

    // erl_tar separates PAX lines at LF and the first space and equals
    // signs. The length prefix is present but is not used for indexing.
    private static void ParseRecords(SortedDictionary<string, Term> attributes, ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            int end = data.IndexOf((byte)'\n');
            if (end < 0) throw Throw(Failure(Term.A(N.MalformedPax)));
            var record = data[..end];
            int space = record.IndexOf((byte)' ');
            if (space <= 0) throw Throw(Failure(Term.A(N.MalformedPax)));
            var pair = record[(space + 1)..];
            int equals = pair.IndexOf((byte)'=');
            if (equals <= 0 || equals + 1 == pair.Length) throw Throw(Failure(Term.A(N.MalformedPax)));
            var key = System.Text.Encoding.Latin1.GetString(pair[..equals]);
            attributes[key] = new BitString(pair[(equals + 1)..]);
            data = data[(end + 1)..];
        }
    }

    private async ValueTask<BigInteger> PaxInteger(Term data)
        => Number(await Bif(N.BinaryInteger, data));

    private async ValueTask<BigInteger> PaxTime(BitString data)
    {
        int dot = data.ByteSpan.IndexOf((byte)'.');
        BigInteger nanoseconds;
        if (dot < 0)
            nanoseconds = await PaxInteger(data) * Billion;
        else
        {
            var seconds = await PaxInteger(new BitString(data.ByteSpan[..dot]));
            var fraction = new byte[NanoDigits];
            Array.Fill(fraction, (byte)'0');
            data.ByteSpan.Slice(dot + 1, Math.Min(NanoDigits, data.ByteLength - dot - 1)).CopyTo(fraction);
            nanoseconds = seconds * Billion + await PaxInteger(new BitString(fraction));
        }

        // parse_pax_time/1 returns the seconds component after discarding
        // the megaseconds part of the traditional Erlang timestamp.
        var microseconds = nanoseconds / 1000;
        var megaseconds = microseconds / ((long)Million * Million);

        return microseconds / Million - megaseconds * Million;
    }

    private async ValueTask Merge(Header header, SortedDictionary<string, Term> attributes)
    {
        foreach (var (key, value) in attributes)
        {
            switch (key)
            {
                case N.Path:
                    header.Name = await Call(UnicodeNativeNames.Module, N.Decode, value);
                    break;
                case N.LinkPath:
                    header.Link = await Call(UnicodeNativeNames.Module, N.Decode, value);
                    break;
                case N.Uname:
                    header.UserName = await Call(UnicodeNativeNames.Module, N.Decode, value);
                    break;
                case N.Gname:
                    header.GroupName = await Call(UnicodeNativeNames.Module, N.Decode, value);
                    break;
                case N.Uid:
                    header.User = await PaxInteger(value);
                    break;
                case N.Gid:
                    header.Group = await PaxInteger(value);
                    break;
                case N.Size:
                    header.Size = await PaxInteger(value);
                    break;
                case N.Atime:
                    header.Accessed = await PaxTime((BitString)value);
                    break;
                case N.Mtime:
                    header.Modified = await PaxTime((BitString)value);
                    break;
                case N.Ctime:
                    header.Created = await PaxTime((BitString)value);
                    break;
            }
        }
    }
}
