// C# port of OTP 29.2.1 lib/stdlib/src/calendar.erl. Copyright Ericsson AB 1996-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using System.Numerics;
using static Erlang.CalendarParameters;
using static Erlang.ErlangCalendarParameters;
using static Erlang.ErlangClockParameters;
using N = Erlang.CalendarNames;
using U = Erlang.ErlangClockNames;

namespace Erlang;

internal static class CalendarClock
{
    internal static long TimeSeconds(CalendarSource source, Term time)
    {
        if (time is not TupleTerm { Items: [Integer h, Integer m, Integer s] }
            || h.Value < 0 || h.Value > MaximumHour
            || m.Value < 0 || m.Value > MaximumMinute
            || s.Value < 0 || s.Value > MaximumSecond)
            throw source.Clause(N.TimeToSeconds, 877, time);

        return (long)h.Value * SecondsPerHour + (long)m.Value * SecondsPerMinute + (long)s.Value;
    }

    internal static BigInteger DateTimeSeconds(CalendarSource source, Term value)
    {
        if (value is not TupleTerm { Items: [var date, var time] })
            throw source.Clause(N.DateTimeToSeconds, 273, value);
        BigInteger days;
        using (source.At(N.DateTimeToSeconds, 1, 274))
            days = CalendarGregorian.Days(source, date);
        using var frame = source.At(N.DateTimeToSeconds, 1, 275);

        return days * SecondsPerDay + TimeSeconds(source, time);
    }

    internal static BigInteger Epoch(CalendarSource source, Term value)
    {
        using var frame = source.At(N.DateTimeToSystem, 1, 973);

        return DateTimeSeconds(source, value) - SecondsToUnixEpoch;
    }

    private static bool DateTimeShape(Term value)
        => value is TupleTerm { Items: [TupleTerm { Items.Count: 3 }, TupleTerm { Items.Count: 3 }] };

    internal static Term Difference(CalendarSource source, Term start, Term end)
    {
        if (!DateTimeShape(start) || !DateTimeShape(end))
            throw source.Clause(
                N.Difference,
                864,
                start,
                end
            );
        BigInteger elapsed;
        using (source.At(N.Difference, 2, 866))
            elapsed = DateTimeSeconds(source, end);
        using (source.At(N.Difference, 2, 867))
            elapsed -= DateTimeSeconds(source, start);

        return FromSeconds(elapsed, false);
    }

    private static TupleTerm Time(long seconds)
        => Term.Tuple(
            Term.I(seconds / SecondsPerHour),
            Term.I(seconds % SecondsPerHour / SecondsPerMinute),
            Term.I(seconds % SecondsPerMinute)
        );

    internal static Term Time(CalendarSource source, Term value)
    {
        if (value.CompareTo(Term.I(0)) < 0 || value.CompareTo(Term.I(SecondsPerDay)) >= 0)
            throw source.Clause(N.SecondsToTime, 703, value);
        if (value is Integer seconds)
            return Time((long)seconds.Value);

        return source.Arithmetic(
            N.SecondsToTime,
            1,
            704,
            ErlangOperators.Remainder,
            value,
            Term.I(SecondsPerDay)
        );
    }

    internal static Term FromSeconds(CalendarSource source, Term value, bool date)
    {
        if (value is Integer seconds)
            return FromSeconds(seconds.Value, date);

        return source.Arithmetic(
            date ? N.SecondsToDateTime : N.SecondsToDaysTime,
            1,
            date ? 329 : 681,
            ErlangOperators.IntegerDivide,
            value,
            Term.I(SecondsPerDay)
        );
    }

    internal static TupleTerm FromSeconds(BigInteger seconds, bool date)
    {
        var days = BigInteger.DivRem(seconds, SecondsPerDay, out var rest);
        if (rest.Sign < 0)
        {
            days--;
            rest += SecondsPerDay;
        }

        return Term.Tuple(date ? CalendarGregorian.Date(days) : new Integer(days), Time((long)rest));
    }

    internal static TupleTerm Universal(BigInteger seconds)
        => FromSeconds(seconds + SecondsToUnixEpoch, true);

    internal static Term Now(CalendarSource source, Term now)
    {
        if (now is not TupleTerm { Items: [var mega, var seconds, _] })
            throw source.Clause(N.NowToDateTime, 541, now);
        Term baseTime = source.Arithmetic(
            N.NowToDateTime,
            1,
            542,
            ErlangOperators.Multiply,
            mega,
            Term.I(SecondsPerMegaSecond)
        );
        Term epoch = source.Arithmetic(
            N.NowToDateTime,
            1,
            542,
            ErlangOperators.Plus,
            baseTime,
            seconds
        );
        Term gregorian = source.Arithmetic(
            N.SystemToDateTime,
            1,
            976,
            ErlangOperators.Plus,
            epoch,
            Term.I(SecondsToUnixEpoch)
        );

        return FromSeconds(source, gregorian, true);
    }

    internal static async ValueTask<Term> NowLocal(CalendarSource source, Term now)
    {
        if (now is not TupleTerm { Items.Count: 3 })
            throw source.Clause(N.NowToLocal, 564, now);
        Term universal;
        using (source.At(N.NowToLocal, 1, 566))
            universal = Now(source, now);
        using var frame = source.At(N.NowToLocal, 1, 565);

        return await source.Bif(ErlangCalendarNames.UniversalToLocal, universal);
    }

    internal static async ValueTask<BigInteger> Convert(
        CalendarSource source,
        Term value,
        Term from,
        Term to
    ) => ((Integer)await source.Bif(
        U.Convert,
        value,
        from,
        to
    )).Value;

    internal static async ValueTask<BigInteger> Factor(CalendarSource source, Term unit) => unit switch
    {
        Atom { Name: U.Second } => BigInteger.One,
        Atom { Name: U.Millisecond } => MillisecondsPerSecond,
        Atom { Name: U.Microsecond } => MicrosecondsPerSecond,
        Atom { Name: U.Nanosecond } => NanosecondsPerSecond,
        Atom { Name: U.Native } => await Convert(
            source,
            Term.I(1),
            Term.A(U.Second),
            unit
        ),
        _ => throw source.Clause(N.Factor, 1058, unit)
    };

    internal static async ValueTask<Term> SystemUniversal(CalendarSource source, Term value, Term unit)
    {
        using var frame = source.At(N.SystemToUniversal, 2, 728);

        return Universal(await Convert(
            source,
            value,
            unit,
            Term.A(U.Second)
        ));
    }

    internal static async ValueTask<Term> SystemLocal(CalendarSource source, Term value, Term unit)
    {
        Term universal;
        using (source.At(N.SystemToLocal, 2, 718))
            universal = await SystemUniversal(source, value, unit);
        using var frame = source.At(N.SystemToLocal, 2, 719);

        return await source.Bif(ErlangCalendarNames.UniversalToLocal, universal);
    }

    internal static async ValueTask<Term> UniversalSystem(CalendarSource source, Term date, Term options)
    {
        Term unit;
        using (source.At(N.UniversalToSystem, 2, 905))
            unit = await source.Option(options, N.Unit, Term.A(U.Second));
        BigInteger factor;
        using (source.At(N.UniversalToSystem, 2, 906))
            factor = await Factor(source, unit);
        using var frame = source.At(N.UniversalToSystem, 2, 907);

        return new Integer(Epoch(source, date) * factor);
    }

    internal static async ValueTask<Term> LocalCandidates(CalendarSource source, Term date)
    {
        Term summer;
        using (source.At(N.LocalToUniversalDst, 1, 509))
            summer = await source.Bif(ErlangCalendarNames.LocalToUniversal, date, Term.A(ErlangBooleanAtoms.True));
        Term standard;
        using (source.At(N.LocalToUniversalDst, 1, 510))
            standard = await source.Bif(ErlangCalendarNames.LocalToUniversal, date, Term.A(ErlangBooleanAtoms.False));

        // Both attempts have to round trip. A gap yields none and a repeated
        // hour yields daylight time first, standard time second.
        bool useSummer;
        using (source.At(N.LocalToUniversalDst, 1, 512))
            useSummer = date.Equals(await source.Bif(ErlangCalendarNames.UniversalToLocal, summer));
        bool useStandard;
        using (source.At(N.LocalToUniversalDst, 1, 513))
            useStandard = date.Equals(await source.Bif(ErlangCalendarNames.UniversalToLocal, standard));
        if (useSummer)
            return useStandard && !summer.Equals(standard) ? Term.List(summer, standard) : Term.List(summer);

        return useStandard ? Term.List(standard) : Nil.Value;
    }

    internal static async ValueTask<Term> LocalSystem(CalendarSource source, Term date, Term options)
    {
        Term candidates;
        using (source.At(N.LocalToSystem, 2, 451))
            candidates = await LocalCandidates(source, date);
        if (candidates is Cons { Tail: Nil } single)
            return await UniversalSystem(source, single.Head, options);

        throw source.Error(
            N.LocalToSystem,
            2,
            candidates is Nil ? 455 : 457,
            Term.Tuple(Term.A(candidates is Nil ? N.NonExistingLocal : N.AmbiguousLocal), date)
        );
    }
}
