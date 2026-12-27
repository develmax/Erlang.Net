// C# port of OTP 29.2.1 lib/stdlib/src/calendar.erl. Copyright Ericsson AB 1996-2026.
// SPDX-License-Identifier: Apache-2.0. See licenses/OTP-LICENSE.txt and the retained source.
namespace Erlang;

internal static class CalendarParameters
{
    // The civil year starts on 1 March in the arithmetic below. This puts
    // the exceptional February day at the end of the year.
    internal const int MarchStart = 60;
    internal const int DaysPerEra = 146097;
    internal const int DaysPerFourCommonYears = 1460;
    internal const int DaysPerCentury = 36524;
    internal const int DaysPerFiveMonths = 153;
    internal const int MonthsPerCycle = 5;
    internal const int March = 3;
    internal const int JanFebShift = 9;
    internal const int MonthRounding = 2;
    internal const int DayNumberShift = 5;
    internal const int FirstThursday = 4;
    internal const int CommonWeekCount = 52;
    internal const int LongWeekCount = 53;
    internal const int DaysToUnixEpoch = 719528;
    internal const long SecondsToUnixEpoch = DaysToUnixEpoch * ErlangCalendarParameters.SecondsPerDay;

    internal const long MinimumRfcSecond = -377705116800;
    internal const long MaximumRfcSecondExclusive = 2932897L * ErlangCalendarParameters.SecondsPerDay;
    internal const int LeapSecond = 60;
    internal const int DecimalBase = 10;
    internal const char DefaultDesignator = 'T';
    internal const int YearWidth = 4;
    internal const int PairWidth = 2;
    internal const int DateTimeWidth = 19;
    internal const int DateTimeByteBits = 8;
    internal const int MonthIndex = 5;
    internal const int DayIndex = 8;
    internal const int HourIndex = 11;
    internal const int MinuteIndex = 14;
    internal const int SecondIndex = 17;
    internal const int MillisecondDigits = 3;
    internal const int MicrosecondDigits = 6;
    internal const int NanosecondDigits = 9;
}
