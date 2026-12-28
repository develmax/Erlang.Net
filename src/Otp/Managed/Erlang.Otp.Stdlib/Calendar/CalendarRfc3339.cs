// C# port of OTP 29.2.1 lib/stdlib/src/calendar.erl. Copyright Ericsson AB 1996-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Numerics;
using static Erlang.CalendarParameters;
using static Erlang.ErlangCalendarParameters;
using N = Erlang.CalendarNames;
using U = Erlang.ErlangClockNames;

namespace Erlang;

internal static partial class CalendarRfc3339
{
    private static readonly FunctionTerm fractionCharacter = new(
        1,
        static (_, args) =>
    {
        Term value = args[0];
        bool digit = value.CompareTo(Term.I('0')) >= 0 && value.CompareTo(Term.I('9')) <= 0;

        return ValueTask.FromResult(CoreModules.Boolean(digit || Is(value, '.')));
    }
    );

    private static bool Is(Term value, char character)
        => value is Integer code && code.Value == character;

    private static int Digits(CalendarSource source, Term digits)
    {
        int result = 0;
        while (digits is Cons { Head: Integer digit } cell && digit.Value >= '0' && digit.Value <= '9')
        {
            result = result * DecimalBase + (int)digit.Value - '0';
            digits = cell.Tail;
        }
        if (digits is not Nil)
            throw source.Clause(
                N.Digits,
                1025,
                digits,
                Term.I(result)
            );

        return result;
    }

    private static bool ReadFields(Term input, Term[] fields, out Term suffix)
    {
        suffix = input;
        for (int index = 0; index < fields.Length; index++)
        {
            if (suffix is not Cons cell)
                return false;
            fields[index] = cell.Head;
            suffix = cell.Tail;
        }

        // OTP accepts any time designator between the day and hour.
        return Is(fields[MonthIndex - 1], '-') && Is(fields[DayIndex - 1], '-')
            && Is(fields[MinuteIndex - 1], ':') && Is(fields[SecondIndex - 1], ':');
    }

    internal static async ValueTask<Term> Parse(CalendarSource source, Term value, Term options)
    {
        if (value is not (BitString { IsBinary: true } or Cons or Nil))
            throw source.Clause(
                N.Parse,
                603,
                value,
                options
            );
        var binary = value as BitString;
        Term prefix = value;
        if (binary is not null)
        {
            int size = Math.Min(binary.BitLength, (DateTimeWidth + 1) * DateTimeByteBits);
            prefix = Cons.From(binary.SliceBits(0, size).ToArray().Select(code => Term.I(code)));
        }

        string function = binary is null ? N.ParseList : N.ParseBinary;
        var fields = new Term[DateTimeWidth];
        Term suffix = Nil.Value;
        bool negative = prefix is Cons sign && Is(sign.Head, '-') && ReadFields(sign.Tail, fields, out suffix);
        if (!negative && !ReadFields(prefix, fields, out suffix))
            throw source.Clause(
                function,
                binary is null ? 633 : 610,
                value,
                options
            );
        int firstLine = binary is null ? negative ? 636 : 646 : negative ? 613 : 623;

        int Number(int index, int line, int width = PairWidth)
        {
            using var frame = source.At(function, 2, line);

            return Digits(source, Term.List(fields[index..(index + width)]));
        }

        int hour = Number(HourIndex, firstLine);
        int minute = Number(MinuteIndex, firstLine + 1);
        int second = Number(SecondIndex, firstLine + 2);
        int year = Number(0, firstLine + 3, YearWidth) * (negative ? -1 : 1);
        int month = Number(MonthIndex, firstLine + 4);
        int day = Number(DayIndex, firstLine + 5);
        if (binary is not null)
        {
            int skip = (DateTimeWidth + (negative ? 1 : 0)) * DateTimeByteBits;
            suffix = await source.Bif(ErlangDataBifNames.BinaryToList, binary.SliceBits(skip, binary.BitLength - skip));
        }

        bool leap = hour == MaximumHour && minute == MaximumMinute && second == LeapSecond;
        var date = Term.Tuple(
            Term.Tuple(Term.I(year), Term.I(month), Term.I(day)),
            Term.Tuple(Term.I(hour), Term.I(minute), Term.I(leap ? MaximumSecond : second))
        );
        Term unit;
        using (source.At(N.ParseComponents, 10, 657))
            unit = await source.Option(options, N.Unit, Term.A(U.Second));
        TupleTerm parts;
        using (source.At(N.ParseComponents, 10, 660))
            parts = (TupleTerm)await source.ListCall(ListModuleNames.SplitWith, fractionCharacter, suffix);
        BigInteger seconds;
        using (source.At(N.ParseComponents, 10, 662))
            seconds = CalendarClock.Epoch(source, date) + (leap ? 1 : 0);
        using (source.At(N.ParseComponents, 10, 663))
            seconds -= ParseOffset(source, parts.Items[1]);
        using (source.At(N.ParseComponents, 10, 664))
            Check(
                source,
                value,
                options,
                seconds
            );

        BigInteger epoch;
        using (source.At(N.ParseComponents, 10, 665))
            epoch = await CalendarClock.Convert(
                source,
                new Integer(seconds),
                Term.A(U.Second),
                unit
            );
        using var fraction = source.At(N.ParseComponents, 10, 666);

        return new Integer(epoch + await Fraction(source, unit, parts.Items[0]));
    }

    private static async ValueTask<BigInteger> Fraction(CalendarSource source, Term unit, Term text)
    {
        if (unit is Atom { Name: U.Second } || text is Nil)
            return BigInteger.Zero;
        using var frame = source.At(N.Fraction, 2, 1056);
        var factor = await CalendarClock.Factor(source, unit);
        Term fraction = await source.Bif(ErlangDataBifNames.ListToFloat, new Cons(Term.I('0'), text));
        Term scaled = CoreModules.Arithmetic(ErlangOperators.Multiply, new Integer(factor), fraction);

        return ((Integer)await source.Bif(ErlangBasicBifNames.Round, scaled)).Value;
    }

    private static void Check(
        CalendarSource source,
        Term value,
        Term options,
        BigInteger seconds
    )
    {
        if (seconds < MinimumRfcSecond || seconds >= MaximumRfcSecondExclusive)
            throw source.Error(
                N.Check,
                3,
                970,
                Term.Tuple(Term.A(ErlangErrorReasons.BadArgument), Term.List(value, options))
            );
    }

    private static long ParseOffset(CalendarSource source, Term value)
    {
        if (value is Cons { Tail: Nil } z && (Is(z.Head, 'Z') || Is(z.Head, 'z')))
            return 0;
        if (value is not Cons { Head: var sign, Tail: Cons { Head: var h1, Tail: Cons { Head: var h2, Tail: var minutes } } })
            throw source.Error(
                N.OffsetString,
                3,
                1003,
                Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), value)
            );
        int hour;
        using (source.At(N.OffsetString, 3, 1004))
            hour = Digits(source, Term.List(h1, h2));
        int minute = 0;
        if (minutes is Cons { Head: var colon, Tail: Cons { Head: var m1, Tail: Cons { Head: var m2, Tail: Nil } } }
            && Is(colon, ':'))
        {
            using var frame = source.At(N.OffsetString, 3, 1007);
            minute = Digits(source, Term.List(m1, m2));
        }
        else if (minutes is not Nil)
        {
            throw source.Error(
                N.OffsetString,
                3,
                1005,
                Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), minutes)
            );
        }

        if (hour > MaximumHour || minute > MaximumMinute)
        {
            using var frame = source.At(N.OffsetString, 3, 1011);

            throw source.Clause(
                N.OffsetSeconds,
                1017,
                Term.I(hour),
                Term.I(minute)
            );
        }
        long offset = hour * SecondsPerHour + minute * SecondsPerMinute;
        if (Is(sign, '-'))
            return -offset;
        if (Is(sign, '+'))
            return offset;

        throw source.Error(
            N.OffsetString,
            3,
            1012,
            Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), sign)
        );
    }
}
