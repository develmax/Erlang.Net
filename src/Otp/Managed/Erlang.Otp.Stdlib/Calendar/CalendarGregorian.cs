// C# port of OTP 29.2.1 lib/stdlib/src/calendar.erl. Copyright Ericsson AB 1996-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Numerics;
using static Erlang.CalendarParameters;
using static Erlang.ErlangCalendarParameters;
using N = Erlang.CalendarNames;

namespace Erlang;

internal static class CalendarGregorian
{
    internal static BigInteger Days(CalendarSource source, Term date)
    {
        if (date is not TupleTerm { Items: [var year, var month, var day] })
            throw source.Clause(N.DateToDays, 257, date);

        return Days(
            source,
            year,
            month,
            day
        );
    }

    internal static BigInteger Days(
        CalendarSource source,
        Term year,
        Term month,
        Term day
    )
    {
        // OTP guards only the day. An out-of-month day is deliberately
        // arithmetical here, while valid_date/3 checks the month boundary.
        if (day is not Integer d || d.Value <= 0)
            throw source.Clause(
                N.DateToDays,
                239,
                year,
                month,
                day
            );

        bool janFeb = month.CompareTo(Term.I(February)) <= 0;
        Term adjusted = janFeb
            ? DateOperation(
                source,
                242,
                ErlangOperators.Minus,
                year,
                Term.I(1)
            )
            : year;
        Term numerator = adjusted.CompareTo(Term.I(0)) >= 0
            ? adjusted
            : DateOperation(
                source,
                243,
                ErlangOperators.Minus,
                adjusted,
                Term.I(GregorianCycleYears - 1)
            );
        BigInteger era = ((Integer)DateOperation(
            source,
            243,
            ErlangOperators.IntegerDivide,
            numerator,
            Term.I(GregorianCycleYears)
        )).Value;
        BigInteger yearOfEra = ((Integer)adjusted).Value - era * GregorianCycleYears;
        Term marchMonth = janFeb
            ? DateOperation(
                source,
                245,
                ErlangOperators.Plus,
                month,
                Term.I(JanFebShift)
            )
            : DateOperation(
                source,
                245,
                ErlangOperators.Minus,
                month,
                Term.I(March)
            );
        Term scaled = DateOperation(
            source,
            246,
            ErlangOperators.Multiply,
            Term.I(DaysPerFiveMonths),
            marchMonth
        );
        Term rounded = DateOperation(
            source,
            246,
            ErlangOperators.Plus,
            scaled,
            Term.I(MonthRounding)
        );
        BigInteger monthStart = ((Integer)DateOperation(
            source,
            246,
            ErlangOperators.IntegerDivide,
            rounded,
            Term.I(MonthsPerCycle)
        )).Value;
        BigInteger yearStart = OrdinaryYearDays * yearOfEra + yearOfEra / LeapYearInterval - yearOfEra / GregorianCenturyYears;

        return era * DaysPerEra + yearStart + monthStart + d.Value - 1 + MarchStart;
    }

    private static Term DateOperation(
        CalendarSource source,
        int line,
        string operation,
        Term left,
        Term right
    ) => source.Arithmetic(
        N.DateToDays,
        3,
        line,
        operation,
        left,
        right
    );

    internal static Term Date(CalendarSource source, Term value)
    {
        if (value is Integer days)
            return Date(days.Value);
        Term z = source.Arithmetic(
            N.DaysToDate,
            1,
            309,
            ErlangOperators.Minus,
            value,
            Term.I(MarchStart)
        );
        if (z.CompareTo(Term.I(0)) < 0)
        {
            z = source.Arithmetic(
                N.DaysToDate,
                1,
                310,
                ErlangOperators.Minus,
                z,
                Term.I(DaysPerEra)
            );
            z = source.Arithmetic(
                N.DaysToDate,
                1,
                310,
                ErlangOperators.Plus,
                z,
                Term.I(1)
            );
        }

        // A float survives subtraction, then fails at the integer division.
        return source.Arithmetic(
            N.DaysToDate,
            1,
            310,
            ErlangOperators.IntegerDivide,
            z,
            Term.I(DaysPerEra)
        );
    }

    internal static TupleTerm Date(BigInteger days)
    {
        BigInteger z = days - MarchStart;
        BigInteger era = ErlangClockState.Floor(z, DaysPerEra);
        int dayOfEra = (int)(z - era * DaysPerEra);
        int yearOfEra = (dayOfEra - dayOfEra / DaysPerFourCommonYears + dayOfEra / DaysPerCentury
            - dayOfEra / (DaysPerEra - 1)) / OrdinaryYearDays;
        int dayOfYear = dayOfEra - (OrdinaryYearDays * yearOfEra + yearOfEra / LeapYearInterval - yearOfEra / GregorianCenturyYears);
        int marchMonth = (MonthsPerCycle * dayOfYear + MonthRounding) / DaysPerFiveMonths;
        int day = dayOfYear - (DaysPerFiveMonths * marchMonth + MonthRounding) / MonthsPerCycle + 1;
        int month = marchMonth < MonthsPerYear - February ? marchMonth + March : marchMonth - JanFebShift;
        BigInteger year = yearOfEra + era * GregorianCycleYears + (month <= February ? 1 : 0);

        return Term.Tuple(new Integer(year), Term.I(month), Term.I(day));
    }

    internal static bool Leap(CalendarSource source, Term year)
    {
        if (year is not Integer y)
            throw source.Clause(N.IsLeap, 343, year);

        return Leap(y.Value);
    }

    private static bool Leap(BigInteger year)
        => year % LeapYearInterval == 0 && (year % GregorianCenturyYears != 0 || year % GregorianCycleYears == 0);

    internal static int LastDay(CalendarSource source, Term year, Term month)
    {
        if (year is not Integer y)
            throw source.Clause(
                N.LastDay,
                410,
                year,
                month
            );
        if (month is not Integer m || m.Value < 1 || m.Value > MonthsPerYear)
            throw source.Clause(
                N.LastDayChecked,
                414,
                year,
                month
            );

        return MonthDays[(int)m.Value] + (m.Value == February && Leap(y.Value) ? 1 : 0);
    }

    internal static bool Valid(CalendarSource source, IReadOnlyList<Term> arguments)
    {
        if (arguments.Count == 1)
        {
            if (arguments[0] is not TupleTerm { Items.Count: 3 } date)
                throw source.Clause(N.Valid, 942, arguments[0]);
            arguments = date.Items;
        }
        if (arguments is not [Integer y, Integer m, Integer d])
            throw source.Clause(N.Valid, 930, arguments.ToArray());

        return m.Value > 0 && m.Value <= MonthsPerYear && d.Value > 0 && d.Value <= LastDay(source, y, m);
    }

    internal static int DayNumber(CalendarSource source, IReadOnlyList<Term> arguments)
    {
        if (arguments.Count == 1)
        {
            if (arguments[0] is not TupleTerm { Items.Count: 3 } date)
                throw source.Clause(N.DayOfWeek, 297, arguments[0]);
            arguments = date.Items;
        }
        using var frame = source.At(N.DayOfWeek, 3, 289);

        return DayNumber(Days(
            source,
            arguments[0],
            arguments[1],
            arguments[2]
        ));
    }

    private static int DayNumber(BigInteger days)
        => (int)(((days + DayNumberShift) % DaysPerWeek + DaysPerWeek) % DaysPerWeek) + 1;

    private static BigInteger FirstWeek(BigInteger january)
    {
        int day = DayNumber(january);

        return january - day + 1 + (day <= FirstThursday ? 0 : DaysPerWeek);
    }

    internal static Term Week(CalendarSource source, Term date)
    {
        if (date is not TupleTerm { Items.Count: 3 } tuple)
            throw source.Clause(N.IsoWeek, 378, date);
        BigInteger days;
        using (source.At(N.IsoWeek, 1, 379))
            days = Days(source, date);

        var year = (Integer)tuple.Items[0];
        BigInteger january = Days(
            source,
            year,
            Term.I(1),
            Term.I(1)
        );
        BigInteger start = FirstWeek(january);
        if (days < start)
        {
            var prior = year.Value - 1;
            var first = january - (Leap(prior) ? LeapYearDays : OrdinaryYearDays);
            bool longYear = DayNumber(first) == FirstThursday || DayNumber(january - 1) == FirstThursday;

            return Term.Tuple(new Integer(prior), Term.I(longYear ? LongWeekCount : CommonWeekCount));
        }
        if (days >= FirstWeek(january + (Leap(year.Value) ? LeapYearDays : OrdinaryYearDays)))
            return Term.Tuple(new Integer(year.Value + 1), Term.I(1));

        return Term.Tuple(year, new Integer((days - start) / DaysPerWeek + 1));
    }
}
