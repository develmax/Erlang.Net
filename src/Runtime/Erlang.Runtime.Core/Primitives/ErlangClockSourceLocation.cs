namespace Erlang;

internal static class ErlangClockSourceLocation
{
    internal const string File = "erlang.erl";
    internal const int ConvertLine = 13514;
    internal const string ErrorModule = RuntimeNativeErrorMetadataNames.ErrorFormatter;
    internal static readonly Term Convert = Term.List(
        Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(File)),
        Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(ConvertLine))
    );
    internal static readonly MapTerm ErrorInfo = new([
        new KeyValuePair<Term, Term>(Term.A(RuntimeNativeErrorMetadataNames.Module), Term.A(ErrorModule))]);
}
