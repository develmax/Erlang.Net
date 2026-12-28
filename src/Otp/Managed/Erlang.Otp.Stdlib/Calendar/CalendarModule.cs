// C# port of OTP 29.2.1 lib/stdlib/src/calendar.erl. Copyright Ericsson AB 1996-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
using N = Erlang.CalendarNames;

namespace Erlang;

internal static class CalendarModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] names)
            {
                foreach (string function in names)
                    target.RegisterReviewedManagedLibrary789(
                        CalendarLibraryNames.Module,
                        function,
                        arity,
                        (context, args) => Invoke(context, function, args)
                    );
            }

            Add(
                0,
                N.Local,
                N.Universal,
                N.IsoWeek
            );
            Add(
                1,
                N.DateToDays,
                N.DateTimeToSeconds,
                N.DayOfWeek
            );
            Add(
                1,
                N.DaysToDate,
                N.SecondsToDateTime,
                N.IsLeap,
                N.IsoWeek
            );
            Add(
                1,
                N.LocalToSystem,
                N.LocalToUniversal,
                N.LocalToUniversalDst
            );
            Add(
                1,
                N.NowToDateTime,
                N.NowToLocal,
                N.NowToUniversal
            );
            Add(
                1,
                N.Parse,
                N.SecondsToDaysTime,
                N.SecondsToTime,
                N.Format
            );
            Add(
                1,
                N.TimeToSeconds,
                N.UniversalToLocal,
                N.UniversalToSystem,
                N.Valid
            );
            Add(
                2,
                N.LastDay,
                N.LocalToSystem,
                N.LocalToUniversal
            );
            Add(
                2,
                N.Parse,
                N.SystemToLocal,
                N.SystemToUniversal
            );
            Add(
                2,
                N.Format,
                N.Difference,
                N.UniversalToSystem
            );
            Add(
                3,
                N.DateToDays,
                N.DayOfWeek,
                N.Valid
            );
        });

    private static async ValueTask<Term> Invoke(ProcessContext context, string function, IReadOnlyList<Term> args)
    {
        using var caller = context.EnterSourceTailCall(CalendarLibraryNames.Module, function);
        var source = new CalendarSource(context);
        if (args.Count == 0)
        {
            Term now = await source.Bif(function == N.Universal ? ErlangCalendarNames.Universal : ErlangCalendarNames.Local);

            return function == N.IsoWeek ? CalendarGregorian.Week(source, ((TupleTerm)now).Items[0]) : now;
        }

        Term value = args[0];
        Term option = args.Count == 2 ? args[1] : Nil.Value;
        switch (function)
        {
            case N.DateToDays:
                return new Integer(args.Count == 1
                    ? CalendarGregorian.Days(source, value)
                    : CalendarGregorian.Days(
                        source,
                        value,
                        args[1],
                        args[2]
                    ));
            case N.DateTimeToSeconds:
                return new Integer(CalendarClock.DateTimeSeconds(source, value));
            case N.DayOfWeek:
                return Term.I(CalendarGregorian.DayNumber(source, args));
            case N.DaysToDate:
                return CalendarGregorian.Date(source, value);
            case N.SecondsToDateTime:
            case N.SecondsToDaysTime:
                return CalendarClock.FromSeconds(source, value, function == N.SecondsToDateTime);
            case N.IsLeap:
                return CoreModules.Boolean(CalendarGregorian.Leap(source, value));
            case N.IsoWeek:
                return CalendarGregorian.Week(source, value);
            case N.LastDay:
                return Term.I(CalendarGregorian.LastDay(source, value, option));
            case N.LocalToSystem:
                return await CalendarClock.LocalSystem(source, value, option);
            case N.LocalToUniversal:
                if (args.Count == 1)
                    return await source.Bif(ErlangCalendarNames.LocalToUniversal, value);
                using (source.At(N.LocalToUniversal, 2, 485))
                    return await source.Bif(ErlangCalendarNames.LocalToUniversal, value, option);
            case N.LocalToUniversalDst:
                return await CalendarClock.LocalCandidates(source, value);
            case N.NowToDateTime:
            case N.NowToUniversal:
                return CalendarClock.Now(source, value);
            case N.NowToLocal:
                return await CalendarClock.NowLocal(source, value);
            case N.Parse:
                return await CalendarRfc3339.Parse(source, value, option);
            case N.SecondsToTime:
                return CalendarClock.Time(source, value);
            case N.SystemToLocal:
                return await CalendarClock.SystemLocal(source, value, option);
            case N.SystemToUniversal:
                return await CalendarClock.SystemUniversal(source, value, option);
            case N.Format:
                return await CalendarRfc3339.Format(source, value, option);
            case N.Difference:
                return CalendarClock.Difference(source, value, option);
            case N.TimeToSeconds:
                return Term.I(CalendarClock.TimeSeconds(source, value));
            case N.UniversalToLocal:
                using (source.At(N.UniversalToLocal, 1, 919))
                    return await source.Bif(ErlangCalendarNames.UniversalToLocal, value);
            case N.UniversalToSystem:
                return await CalendarClock.UniversalSystem(source, value, option);
            case N.Valid:
                return CoreModules.Boolean(CalendarGregorian.Valid(source, args));
            default:
                throw new ArgumentOutOfRangeException(nameof(function));
        }
    }
}
