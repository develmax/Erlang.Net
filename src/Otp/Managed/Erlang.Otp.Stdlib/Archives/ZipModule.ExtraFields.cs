// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    private static TupleTerm Metadata(
        Term size,
        bool directory,
        Term accessed,
        Term modified,
        Term created,
        int mode,
        Term uid,
        Term gid
    )
        => Term.Tuple(
            Term.A(N.FileInfo),
            size,
            Term.A(directory ? F.Directory : N.Regular),
            Term.A(N.ReadWrite),
            accessed,
            modified,
            created,
            Term.I(mode),
            Term.I(1),
            Term.I(0),
            Term.I(0),
            Term.I(0),
            uid,
            gid
        );

    private async ValueTask<Term> Posix(Term value)
        => value is Integer or Atom { Name: N.Undefined } ? value : await Bif(N.Timestamp, await Bif(N.Universal, value));

    private ValueTask<Term> Local(Term seconds)
        => Call(
            CalendarLibraryNames.Module,
            N.LocalConvert,
            seconds,
            Term.A(N.Second)
        );

    private ValueTask<Term> ModifiedDate(Header entry)
        => entry.ModifiedTime is Atom { Name: N.Undefined } ? DosDate(entry) : Local(entry.ModifiedTime);

    private ValueTask<Term> AccessedDate(Header entry)
        => entry.AccessedTime is Atom { Name: N.Undefined } ? DosDate(entry) : Local(entry.AccessedTime);

    private ValueTask<Term> CreatedDate(Header entry)
        => entry.CreatedTime is Atom { Name: N.Undefined } ? ValueTask.FromResult(entry.CreatedTime) : Local(entry.CreatedTime);

    private async ValueTask<Term> DosDate(Header entry)
    {
        int hour = entry.Time >> 11;
        int minute = (entry.Time >> 5) & 63;
        int seconds = (entry.Time & 31) * 2;
        Term date = Term.Tuple(Term.I((entry.Date >> 9) + FirstYear), Term.I((entry.Date >> 5) & 15), Term.I(entry.Date & 31));
        Term time = Term.Tuple(Term.I(hour), Term.I(minute), Term.I(seconds < 60 ? seconds : 0));
        Term result = Term.Tuple(date, time);
        if (seconds < 60) return result;
        var start = await Call(CalendarLibraryNames.Module, N.Gregorian, result);

        return await Call(CalendarLibraryNames.Module, N.FromGregorian, new Integer(Number(start) + seconds));
    }

    private async ValueTask SetDosDate(Header header, Term seconds)
    {
        var local = await Local(seconds);
        if (local is not TupleTerm
            {
                Items: [TupleTerm { Items: [Integer year, Integer month, Integer day] },
            TupleTerm { Items: [Integer hour, Integer minute, Integer second] }]
            }) throw Match(local);
        if (year.Value < FirstYear)
        {
            _ = await Call(
                ErrorLoggerLibraryNames.Module,
                N.Format,
                Term.String(N.EpochWarning),
                Nil.Value
            );
            header.Date = (1 << 5) | 1;
            header.Time = 0;

            return;
        }
        header.Date = (int)((year.Value - FirstYear) & 127) << 9 | (int)month.Value << 5 | (int)day.Value;
        header.Time = (int)hour.Value << 11 | (int)minute.Value << 5 | (int)second.Value / 2;
    }

    private List<(int Tag, BitString Data)> Extras(ReadOnlySpan<byte> bytes)
    {
        var items = new List<(int, BitString)>();
        while (!bytes.IsEmpty)
        {
            if (bytes.Length < 4 || U16(bytes[2..]) > bytes.Length - 4)
                throw Clause(N.ParseExtra, 2006, new BitString(bytes));
            int length = U16(bytes[2..]);
            items.Add((U16(bytes), new BitString(bytes.Slice(4, length))));
            bytes = bytes[(4 + length)..];
        }

        return items;
    }

    private void Update(Header header, BitString bytes, Options settings)
    {
        List<(int Tag, BitString Data)> extras;
        using (Frame(N.UpdateExtras, 3, 1972))
            extras = Extras(bytes.ByteSpan);
        foreach (var (tag, data) in extras)
        {
            switch (tag)
            {
                case Zip64:
                    UpdateSizes(header, data.ByteSpan);
                    break;
                case ExtendedTime when settings.Extended:
                    UpdateTimes(header, data);
                    break;
                case Unix3 when settings.Owners:
                    UpdateOwners(header, data);
                    break;
            }
        }
    }

    private static void UpdateSizes(Header header, ReadOnlySpan<byte> data)
    {
        while (data.Length >= sizeof(ulong))
        {
            ulong value = U64(data);
            if (header.Original == uint.MaxValue)
                header.Original = value;
            else if (header.Compressed == uint.MaxValue)
                header.Compressed = value;
            else if (header.Offset == uint.MaxValue)
                header.Offset = value;
            else
                break;
            data = data[sizeof(ulong)..];
        }
    }

    private void UpdateTimes(Header header, BitString bytes)
    {
        var data = bytes.ByteSpan;
        if (data.IsEmpty) throw Clause(
            N.UpdateDate,
            1987,
            HeaderRecord(header),
            bytes
        );
        int flags = data[0];
        data = data[1..];
        for (int index = 0; index < 3; index++)
        {
            if ((flags & (1 << index)) == 0 || data.IsEmpty) continue;
            if (data.Length < sizeof(uint))
                throw Clause(
                    N.UpdateDate,
                    1993,
                    HeaderRecord(header),
                    Term.I(1),
                    new BitString(data),
                    Term.I(10 + index)
                );
            Term value = Term.I(U32(data));
            if (index == 0)
                header.ModifiedTime = value;
            else if (index == 1)
                header.AccessedTime = value;
            else
                header.CreatedTime = value;
            data = data[sizeof(uint)..];
        }
        if (!data.IsEmpty)
            throw Error(
                N.UpdateDate,
                2,
                1990,
                Match(Term.Tuple(HeaderRecord(header), new BitString(data))).Reason
            );
    }

    private void UpdateOwners(Header header, BitString bytes)
    {
        var data = bytes.ByteSpan;
        if (!data.IsEmpty && data[0] != 1) return;
        if (data.Length < 3 || data.Length < 3 + data[1] || data.Length != 3 + data[1] + data[2 + data[1]])
            throw Clause(
                N.UpdateOwner,
                2001,
                HeaderRecord(header),
                bytes
            );
        int size = data[1];
        header.Uid = new Integer(new BigInteger(data.Slice(2, size), isUnsigned: true));
        header.Gid = new Integer(new BigInteger(data[(3 + size)..], isUnsigned: true));
    }

    private static TupleTerm HeaderRecord(Header entry)
    {
        var fields = new List<Term>
        {
            Term.A(entry.Central ? N.Central : N.LocalHeader),
            Term.I(entry.Version), Term.I(entry.Flags), Term.I(entry.Method), Term.I(entry.Time), Term.I(entry.Date),
            Term.I(entry.Checksum), new Integer(entry.Compressed), new Integer(entry.Original),
            entry.ModifiedTime, entry.AccessedTime, entry.CreatedTime, entry.Uid, entry.Gid
        };
        if (entry.Central)
        {
            fields.Add(Term.I(entry.Creator));
            fields.Add(entry.SystemId < N.Systems.Length
                ? new BitString(System.Text.Encoding.ASCII.GetBytes(N.Systems[entry.SystemId])) : Term.I(entry.SystemId));
        }
        fields.Add(Term.I(entry.NameLength));
        fields.Add(Term.I(entry.ExtraLength));
        if (entry.Central)
        {
            fields.Add(Term.I(entry.CommentLength));
            fields.Add(Term.I(entry.Disk));
            fields.Add(Term.I(entry.InternalAttributes));
            fields.Add(Term.I(entry.Attributes));
            fields.Add(new Integer(entry.Offset));
        }
        else
            fields.Add(Term.A(N.Undefined));

        return Term.Tuple(fields.ToArray());
    }
}
