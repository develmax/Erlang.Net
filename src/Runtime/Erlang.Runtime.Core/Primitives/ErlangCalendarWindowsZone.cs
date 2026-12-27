// Windows time conversion follows OTP 29.2.1 erts/emulator/sys/win32/sys_time.c.
// Copyright Ericsson AB. SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class ErlangCalendarWindowsZone
{
    // ERTS snapshots one TIME_ZONE_INFORMATION at startup. Applying the entire
    // historical adjustment table changes past dates when a jurisdiction changes rules.
    private static readonly TimeZoneInfo zone = ReadZone();
    private static readonly TimeZoneInfo.AdjustmentRule? rule = CurrentRule();

    private static TimeZoneInfo ReadZone()
    {
        string? name = Environment.GetEnvironmentVariable(ErlangCalendarNames.TimeZoneEnvironment);
        if (!string.IsNullOrEmpty(name) && TimeZoneInfo.TryFindSystemTimeZoneById(name, out var selected)
            && !selected.HasIanaId)
            return selected;

        return TimeZoneInfo.Local;
    }

    private static TimeZoneInfo.AdjustmentRule? CurrentRule()
    {
        DateTime today = DateTime.UtcNow.Date;

        return zone.GetAdjustmentRules().FirstOrDefault(item => item.DateStart <= today && today <= item.DateEnd);
    }

    private static TimeSpan StandardOffset => zone.BaseUtcOffset + (rule?.BaseUtcOffsetDelta ?? TimeSpan.Zero);

    internal static TimeSpan UniversalOffset(DateTime utc)
        => StandardOffset + (InSummer(utc.Year, utc.Ticks) ? rule!.DaylightDelta : TimeSpan.Zero);

    internal static TimeSpan LocalOffset(DateTime local, string dst)
    {
        TimeSpan standard = StandardOffset;
        if (rule is null || dst == ErlangBooleanAtoms.False)
            return standard;

        // As in sys_mktime, test the UTC candidate using the standard bias.
        // Compare ticks so that a late date in year 9999 can cross into year
        // 10000 without constructing a DateTime outside its supported range.
        bool daylight = dst == ErlangBooleanAtoms.True || InSummer(local.Year, local.Ticks - standard.Ticks);

        return daylight ? standard + rule.DaylightDelta : standard;
    }

    private static bool InSummer(int year, long utcTicks)
    {
        if (rule is null || rule.DaylightDelta == TimeSpan.Zero)
            return false;
        long start = Transition(year, rule.DaylightTransitionStart).Ticks - StandardOffset.Ticks;
        long stop = Transition(year, rule.DaylightTransitionEnd).Ticks - StandardOffset.Ticks - rule.DaylightDelta.Ticks;

        return utcTicks >= start && utcTicks < stop;
    }

    private static DateTime Transition(int year, TimeZoneInfo.TransitionTime transition)
    {
        int last = DateTime.DaysInMonth(year, transition.Month);
        int day = Math.Min(transition.Day, last);
        if (!transition.IsFixedDateRule)
        {
            var first = new DateTime(year, transition.Month, 1).DayOfWeek;
            int days = ErlangCalendarParameters.DaysPerWeek;
            day = 1 + ((int)transition.DayOfWeek - (int)first + days) % days + (transition.Week - 1) * days;
            if (day > last)
                day -= days;
        }

        return new DateTime(year, transition.Month, day) + transition.TimeOfDay.TimeOfDay;
    }
}
