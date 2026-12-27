namespace Erlang;

internal static class ErlangCalendarRegistrations
{
    public static void Register(ModuleRegistry registry)
    {
        void Add(string name, int arity, Func<IReadOnlyList<Term>, Term> body) => registry.Register(
            ErlangModuleNames.Module,
            name,
            arity,
            (_, arguments) => ValueTask.FromResult(body(arguments))
        );
        foreach (string operation in new[] { ErlangCalendarNames.Date, ErlangCalendarNames.Time, ErlangCalendarNames.Local, ErlangCalendarNames.Universal })
            Add(operation, 0, _ => ErlangCalendar.Current(operation));
        registry.Register(
            ErlangModuleNames.Module,
            ErlangCalendarNames.LocalToUniversal,
            1,
            LocalToUniversal
        );
        Add(ErlangCalendarNames.LocalToUniversal, 2, ErlangCalendar.ToUniversal);
        Add(ErlangCalendarNames.UniversalToLocal, 1, arguments => ErlangCalendar.ToLocal(arguments[0]));
        Add(ErlangCalendarNames.UniversalToEpoch, 1, arguments => ErlangCalendar.ToEpoch(arguments[0]));
        Add(ErlangCalendarNames.EpochToUniversal, 1, arguments => ErlangCalendar.FromEpoch(arguments[0]));
    }

    // erlang:localtime_to_universaltime/1 re-raises errors with the wrapper
    // arguments and erlang.erl:error_with_info/2, just like convert_time_unit/3.
    private static ValueTask<Term> LocalToUniversal(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        try
        {
            return ValueTask.FromResult(ErlangCalendar.ToUniversal(arguments));
        }
        catch (ErlangException error)
        {
            throw error.WithCapturedStack(context.CaptureErrorStack(
                Cons.From(arguments),
                ErlangClockSourceLocation.ErrorInfo,
                ErlangCalendarNames.LocalToUniversal,
                ErlangClockSourceLocation.ErrorWithInfo
            ));
        }
    }
}
