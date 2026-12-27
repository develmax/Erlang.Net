namespace Erlang;

internal static class ErlangClockRegistrations
{
    public static void Register(ModuleRegistry registry)
    {
        void Add(string name, int arity, Func<ErlangClockState, IReadOnlyList<Term>, Term> body) => registry.Register(
            ErlangModuleNames.Module,
            name,
            arity,
            (context, arguments) => ValueTask.FromResult(body(context.Runtime.Clock, arguments))
        );
        registry.Register(
            ErlangModuleNames.Module,
            ErlangClockNames.Convert,
            3,
            (context, arguments) =>
        {
            try
            {
                return ValueTask.FromResult(ErlangClockState.Convert(arguments));
            }
            catch (ErlangException error)
            {
                throw error.WithCapturedStack(context.CaptureErrorStack(
                    Cons.From(arguments),
                    ErlangClockSourceLocation.ErrorInfo,
                    ErlangClockNames.Convert,
                    ErlangClockSourceLocation.ErrorWithInfo
                ));
            }
        }
        );
        foreach (string clock in new[] { ErlangClockNames.MonotonicTime, ErlangClockNames.SystemTime, ErlangClockNames.TimeOffset })
        {
            Add(clock, 0, (state, arguments) => state.Clock(clock, arguments));
            Add(clock, 1, (state, arguments) => state.Clock(clock, arguments));
        }
        Add(ErlangClockNames.Timestamp, 0, (state, _) => state.Timestamp(false));
        Add(ErlangClockNames.Now, 0, (state, _) => state.Timestamp(true));
        foreach (int arity in new[] { 0, 1 })
            registry.Register(
                ErlangModuleNames.Module,
                ErlangClockNames.UniqueInteger,
                arity,
                (context, arguments) => ValueTask.FromResult(ErlangClockState.Unique(context, arguments))
            );
    }
}
