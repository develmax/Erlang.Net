// SPDX-License-Identifier: Apache-2.0
// Date display from OTP-29.2.1 lib/stdlib/src/zip.erl and erl_tar.erl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Globalization;

namespace Erlang;

internal static class ArchiveDateText
{
    private const string TwoAsterisks = "**";
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    internal static int LastMonth => Months.Length;

    // Keep the nested shape of the data passed to the actual io:format/2
    // group leader request, including the field padding for one-digit days.
    internal static Term Format(
        Integer year,
        Integer month,
        Integer day,
        Integer hour,
        Integer minute
    )
    {
        string digits = day.Value.ToString(CultureInfo.InvariantCulture);
        Term dayText = digits.Length switch
        {
            1 => Term.List(Term.List(Term.I(' ')), Term.I(digits[0])),
            2 => Term.String(digits),
            _ => Term.String(TwoAsterisks)
        };

        static Term TwoDigits(Integer number)
            => Term.String((number.Value + 100).ToString(CultureInfo.InvariantCulture)[1..]);

        return Term.List(
            Term.String(Months[(int)month.Value - 1]),
            Term.I(' '),
            dayText,
            Term.I(' '),
            TwoDigits(hour),
            Term.I(':'),
            TwoDigits(minute),
            Term.I(' '),
            Term.String(year.Value.ToString(CultureInfo.InvariantCulture))
        );
    }
}
