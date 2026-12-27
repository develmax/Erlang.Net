// C# port of OTP 29.2.1 lib/stdlib/src/calendar.erl. Copyright Ericsson AB 1996-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
namespace Erlang;

internal static class CalendarNames
{
    internal const string Source = "calendar.erl";
    internal const string DateToDays = "date_to_gregorian_days";
    internal const string DateTimeToSeconds = "datetime_to_gregorian_seconds";
    internal const string DayOfWeek = "day_of_the_week";
    internal const string DaysToDate = "gregorian_days_to_date";
    internal const string SecondsToDateTime = "gregorian_seconds_to_datetime";
    internal const string IsLeap = "is_leap_year";
    internal const string IsoWeek = "iso_week_number";
    internal const string LastDay = "last_day_of_the_month";
    internal const string LastDayChecked = "last_day_of_the_month1";
    internal const string Local = "local_time";
    internal const string LocalToSystem = "local_time_to_system_time";
    internal const string LocalToUniversal = "local_time_to_universal_time";
    internal const string LocalToUniversalDst = "local_time_to_universal_time_dst";
    internal const string NowToDateTime = "now_to_datetime";
    internal const string NowToLocal = "now_to_local_time";
    internal const string NowToUniversal = "now_to_universal_time";
    internal const string Parse = "rfc3339_to_system_time";
    internal const string SecondsToDaysTime = "seconds_to_daystime";
    internal const string SecondsToTime = "seconds_to_time";
    internal const string SystemToLocal = "system_time_to_local_time";
    internal const string SystemToUniversal = "system_time_to_universal_time";
    internal const string Format = "system_time_to_rfc3339";
    internal const string Difference = "time_difference";
    internal const string TimeToSeconds = "time_to_seconds";
    internal const string Universal = "universal_time";
    internal const string UniversalToLocal = "universal_time_to_local_time";
    internal const string UniversalToSystem = "universal_time_to_system_time";
    internal const string Valid = "valid_date";

    internal const string NonExistingLocal = "non_existing_local_time";
    internal const string AmbiguousLocal = "ambiguous_local_time";
    internal const string DateTimeToSystem = "datetime_to_system_time";
    internal const string SystemToDateTime = "system_time_to_datetime";
    internal const string ParseList = "rfc3339_to_system_time_list";
    internal const string ParseBinary = "rfc3339_to_system_time_bin";
    internal const string ParseComponents = "rfc3339_to_system_time_1";
    internal const string FormatComponents = "system_time_to_rfc3339_do";
    internal const string Check = "check";
    internal const string OffsetAdjustment = "offset_adjustment";
    internal const string OffsetString = "offset_string_adjustment";
    internal const string OffsetSeconds = "offset_seconds";
    internal const string Digits = "digits";
    internal const string LocalOffset = "local_offset";
    internal const string Fraction = "fraction";
    internal const string Factor = "factor";

    internal const string Unit = "unit";
    internal const string Offset = "offset";
    internal const string Designator = "time_designator";
    internal const string Return = "return";
    internal const string String = "string";
    internal const string Binary = "binary";
}
