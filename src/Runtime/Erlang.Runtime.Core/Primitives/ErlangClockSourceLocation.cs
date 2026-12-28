namespace Erlang;

internal static class ErlangClockSourceLocation
{
    internal const string File = "erlang.erl";
    internal const int ErrorWithInfoLine = 13514;
    internal const string ErrorModule = RuntimeNativeErrorMetadataNames.ErrorFormatter;
    internal static readonly Term ErrorWithInfo = Term.List(
        Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(File)),
        Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(ErrorWithInfoLine))
    );
    internal static readonly MapTerm ErrorInfo = new([
        new KeyValuePair<Term, Term>(Term.A(RuntimeNativeErrorMetadataNames.Module), Term.A(ErrorModule))]);
}
