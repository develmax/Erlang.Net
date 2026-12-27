// C# port of OTP 29.2.1 lib/stdlib/src/calendar.erl. Copyright Ericsson AB 1996-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Globalization;
using System.Numerics;
using static Erlang.CalendarParameters;
using static Erlang.ErlangCalendarParameters;
using static Erlang.ErlangClockParameters;
using N = Erlang.CalendarNames;
using U = Erlang.ErlangClockNames;

namespace Erlang;

internal static partial class CalendarRfc3339
{
    internal static async ValueTask<Term> Format(CalendarSource source, Term time, Term options)
    {
        Term unit;
        using (source.At(N.Format, 2, 798))
            unit = await source.Option(options, N.Unit, Term.A(U.Second));
        Term offset;
        using (source.At(N.Format, 2, 799))
            offset = await source.Option(options, N.Offset, Nil.Value);
        if (unit is Atom { Name: U.Native })
        {
            var milliseconds = Term.A(U.Millisecond);
            using (source.At(N.Format, 2, 802))
                time = new Integer(await CalendarClock.Convert(
                    source,
                    time,
                    unit,
                    milliseconds
                ));
            if (offset is Integer)
            {
                using var frame = source.At(N.Format, 2, 806);
                offset = new Integer(await CalendarClock.Convert(
                    source,
                    offset,
                    unit,
                    milliseconds
                ));
            }
            unit = milliseconds;
        }

        Term designator;
        using (source.At(N.FormatComponents, 4, 816))
            designator = await source.Option(options, N.Designator, Term.I(DefaultDesignator));
        BigInteger adjustment;
        using (source.At(N.FormatComponents, 4, 819))
            adjustment = await Adjustment(
                source,
                time,
                unit,
                offset
            );
        // Offset minutes truncate towards zero. Calendar seconds, by contrast,
        // must round down, including fractions immediately before the epoch.
        adjustment = adjustment / SecondsPerMinute * SecondsPerMinute;
        BigInteger scaled;
        using (source.At(N.FormatComponents, 4, 821))
            scaled = await CalendarClock.Convert(
                source,
                new Integer(adjustment),
                Term.A(U.Second),
                unit
            );
        Term adjusted = source.Arithmetic(
            N.FormatComponents,
            4,
            822,
            ErlangOperators.Plus,
            time,
            new Integer(scaled)
        );
        BigInteger factor;
        using (source.At(N.FormatComponents, 4, 823))
            factor = await CalendarClock.Factor(source, unit);
        if (adjusted is not Integer ticks)
            return source.Arithmetic(
                N.FormatComponents,
                4,
                824,
                ErlangOperators.IntegerDivide,
                adjusted,
                new Integer(factor)
            );
        BigInteger seconds = ErlangClockState.Floor(ticks.Value, factor);
        using (source.At(N.FormatComponents, 4, 829))
            Check(
                source,
                time,
                options,
                seconds
            );
        TupleTerm parts = CalendarClock.Universal(seconds);
        var date = ((TupleTerm)parts.Items[0]).Items;
        var clock = ((TupleTerm)parts.Items[1]).Items;
        Term fields = Term.List(
            Pad(((Integer)date[0]).Value, YearWidth),
            Term.String("-"),
            Pad(((Integer)date[1]).Value, PairWidth),
            Term.String("-"),
            Pad(((Integer)date[2]).Value, PairWidth),
            Term.List(designator),
            Pad(((Integer)clock[0]).Value, PairWidth),
            Term.String(":"),
            Pad(((Integer)clock[1]).Value, PairWidth),
            Term.String(":"),
            Pad(((Integer)clock[2]).Value, PairWidth),
            FractionText(factor, ticks.Value - seconds * factor),
            OffsetText(offset, adjustment)
        );

        Term result;
        using (source.At(N.FormatComponents, 4, 835))
            result = await source.Option(options, N.Return, Term.A(N.String));
        if (result is Atom { Name: N.String })
            return await source.ListCall(ListModuleNames.Append, fields);
        if (result is Atom { Name: N.Binary })
        {
            using var frame = source.At(N.FormatComponents, 4, 839);

            return await source.Bif(ErlangDataBifNames.IolistToBinary, fields);
        }

        throw source.Error(
            N.FormatComponents,
            4,
            835,
            Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), result)
        );
    }

    private static async ValueTask<BigInteger> Adjustment(
        CalendarSource source,
        Term time,
        Term unit,
        Term offset
    )
    {
        if (offset is Cons)
            return ParseOffset(source, offset);
        if (offset is Integer)
            return await CalendarClock.Convert(
                source,
                offset,
                unit,
                Term.A(U.Second)
            );
        if (offset is not Nil)
            throw source.Clause(
                N.OffsetAdjustment,
                991,
                time,
                unit,
                offset
            );

        Term universal;
        using (source.At(N.LocalOffset, 2, 1032))
            universal = await CalendarClock.SystemUniversal(source, time, unit);
        Term local;
        using (source.At(N.LocalOffset, 2, 1033))
            local = await source.Bif(ErlangCalendarNames.UniversalToLocal, universal);

        return CalendarClock.DateTimeSeconds(source, local) - CalendarClock.DateTimeSeconds(source, universal);
    }

    private static Term FractionText(BigInteger factor, BigInteger value)
    {
        if (factor.IsOne)
            return Nil.Value;
        int width = (long)factor switch
        {
            MillisecondsPerSecond => MillisecondDigits,
            MicrosecondsPerSecond => MicrosecondDigits,
            NanosecondsPerSecond => NanosecondDigits,
            _ => throw new ArgumentOutOfRangeException(nameof(factor))
        };

        return new Cons(Term.I('.'), Pad(value, width));
    }

    private static Term Pad(BigInteger number, int width)
        => Term.String(number.ToString("D" + width, CultureInfo.InvariantCulture));

    private static Term OffsetText(Term option, BigInteger seconds)
    {
        if (option is Cons)
            return option;
        BigInteger absolute = BigInteger.Abs(seconds);
        var hour = (absolute / SecondsPerHour).ToString("D2", CultureInfo.InvariantCulture);
        var minute = (absolute % SecondsPerHour / SecondsPerMinute).ToString("D2", CultureInfo.InvariantCulture);

        return Term.String((seconds.Sign < 0 ? "-" : "+") + hour + ":" + minute);
    }
}
