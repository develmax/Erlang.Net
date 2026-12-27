namespace Erlang;

internal static class ErlangErrorHelperMetadata
{
    internal static MapTerm Info { get; } = new([
        new(Term.A(RuntimeExceptionNames.Module), Term.A(ErlangSizeErrorNames.Formatter))
    ]);

    internal static Term BadArgumentWithInfo { get; } = Term.List(
        Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(PortErrorSourceLocationNames.FileName)),
        Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(ErlangErrorHelperNames.BadArgumentWithInfoLine))
    );

    // OTP 29.2.1 erlang.erl error_with_inherited_info/3, when the
    // original stack frame carries an error_info tuple.
    internal static Term InheritedInfo { get; } = Term.List(
        Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(PortErrorSourceLocationNames.FileName)),
        Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(ErlangErrorHelperNames.InheritedInfoLine))
    );

    internal static Term SpawnOptionTupleCaller { get; } = Term.List(
        Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(PortErrorSourceLocationNames.FileName)),
        Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(ErlangErrorHelperNames.SpawnOptionTupleLine))
    );
}
