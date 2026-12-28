namespace Erlang;

internal readonly struct EtsCompiledDispatch(
    MatchSpecProgram? legacy,
    MatchSavedReader? native
) : IDisposable
{
    internal MatchSpecResult RunCompiled638(ProcessContext context, Term against)
        => native is null
            ? (legacy ?? throw new InvalidOperationException(EtsCompiledDispatchNames.Invalid)).RunNative419(context, against)
            : new(
                true,
                native.CopyResult634(context.Runtime, context.Cancellation),
                false,
                false
            );

    internal MatchSpecResult RunCursor638(ProcessContext context, Term against, bool copyResult = true)
        => native is null
            ? (legacy ?? throw new InvalidOperationException(EtsCompiledDispatchNames.Invalid)).RunSelection(context, against, copyResult)
            : new(
                true,
                native.CopyResult634(context.Runtime, context.Cancellation),
                false,
                false
            );

    public void Dispose() => native?.Dispose();
}
