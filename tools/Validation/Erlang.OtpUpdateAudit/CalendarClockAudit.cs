using System.Globalization;
using Erlang;

internal static class CalendarClockAudit
{
    internal const string Module = "calendar";
    private const string Local = "local_time";
    private const string Universal = "universal_time";
    private const string Week = "iso_week_number";
    private const string ErlangModule = "erlang";
    private const string LocalClock = "localtime";
    private const string UniversalClock = "universaltime";

    // Clock readings cannot be replayed later as absolute times. Compare with
    // readings of the corresponding primitive on either side of the call.
    internal static async ValueTask<Term> Observe(ProcessRuntime runtime, ProcessContext caller, string function)
    {
        async ValueTask<Term> Read()
        {
            string clock = function switch
            {
                Local or Week => LocalClock,
                Universal => UniversalClock,
                _ => throw new ArgumentOutOfRangeException(nameof(function))
            };
            var result = (TupleTerm)await runtime.Modules.Call(caller, ErlangModule, clock);
            if (function != Week)
                return result;
            var date = ((TupleTerm)result.Items[0]).Items;
            var current = new DateTime(
                (int)((Integer)date[0]).Value,
                (int)((Integer)date[1]).Value,
                (int)((Integer)date[2]).Value
            );

            return Term.Tuple(Term.I(ISOWeek.GetYear(current)), Term.I(ISOWeek.GetWeekOfYear(current)));
        }

        var before = await Read();
        var actual = await runtime.Modules.Call(caller, Module, function);
        var after = await Read();

        return Term.Tuple(
            Term.A(before.CompareTo(actual) <= 0 ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False),
            Term.A(actual.CompareTo(after) <= 0 ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False)
        );
    }
}
