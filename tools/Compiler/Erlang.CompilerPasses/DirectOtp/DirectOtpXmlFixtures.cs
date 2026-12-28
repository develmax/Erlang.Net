using A = DirectOtpSsaNames;
using L = DirectOtpLibraryNames;
using T = DirectOtpTraversalNames;
using X = DirectOtpXmlNames;

internal static class DirectOtpXmlFixtures
{
    private const string Inherit = "run(X) -> check_inheritance(X, []).\n"
        + "check_inheritance(M, V) -> case M:'#xml-inheritance#'() of [] -> [M|V]; R -> R end.";
    private const string Dispatch = """
        run(X) -> apply_text_cb(X, X).
        apply_text_cb(Ms, X) -> apply_cb(Ms, '#text#', '#text#', [X]).
        apply_cb(Ms, F, Df, Args) -> apply_cb(Ms, F, Df, Args, length(Args)).
        apply_cb(Ms, F, Df, Args, A) -> apply_cb(Ms, F, Df, Args, A, Ms).
        apply_cb([M|Ms], F, Df, Args, A, Ms0) ->
            case erlang:function_exported(M, F, A) of
                true -> apply(M, F, Args);
                false -> apply_cb(Ms, F, Df, Args, A, Ms0)
            end;
        apply_cb([], Df, Df, Args, _A, _Ms0) -> exit({unknown_tag,{Df, Args}});
        apply_cb([], F, Df, Args, A, Ms0) -> apply_cb(Ms0, Df, Df, [F|Args], A+1).
        """;
    private const string Validate = """
        run(X) -> validate(X, X).
        validate(X, Y) ->
            try do_validation(X, Y, X, Y)
            catch error:R:S -> {R,S}; exit:R -> R end.
        do_validation(X, _, _, _) -> X.
        """;
    private const string Spaces = "run(X) -> whitespace(X).\nwhitespace([]) -> true;\n"
        + "whitespace([H|T]) when H == 32; H == 13; H == 10; H == 9 -> whitespace(T);\n"
        + "whitespace(_) -> false.";
    private const string Empty = "run(X) when length(X) == 0 -> yes; run(_) -> no.";
    private static readonly string[] Calls = [L.AddCall, A.Apply, T.ExitCall, X.ExportedCall, L.LengthCall];

    private static string Edit(string source, string value, string replacement)
        => source.Contains(value, StringComparison.Ordinal) ? source.Replace(value, replacement, StringComparison.Ordinal)
            : throw new InvalidOperationException(DirectOtpDiagnostics.Pin);

    internal static readonly (string Module, string Source, string[] Imports)[] Accept =
    [
        (X.Module, Inherit, [A.Apply]),
        (X.Module, Dispatch, Calls),
        (X.Validate, Validate, []),
        (X.Validate, Empty, [L.LengthCall]),
        (X.Validate, Spaces, [DirectOtpServiceNames.ExactCall]),
        (X.Validate, "run(X) when X /= other -> yes; run(_) -> no.", [])
    ];

    internal static readonly (string Module, string Source, string[] Imports)[] Reject =
    [
        (X.Module, Inherit, []),
        (X.Module, Inherit, [A.Apply, X.ExportedCall]),
        (X.Validate, Inherit, [A.Apply]),
        (X.Module, "run(M) -> M:'#xml-inheritance#'().", [A.Apply]),
        (X.Module, "run(M) -> apply(M, test, []).", [A.Apply]),
        (X.Module, "run(M) -> erlang:function_exported(M, test, 0).", [X.ExportedCall]),
        (X.Module, "run(L) -> hd(L).", []),
        (X.Module, Edit(Inherit, "case M:", "case V:"), [A.Apply]),
        (X.Module, Edit(Inherit, "inheritance#'()", "inheritance#'(V)"), [A.Apply]),
        (X.Module, Edit(Inherit, "inheritance#", "other#"), [A.Apply]),
        (X.Module, Edit(Dispatch, "exported(M, F, A)", "exported(M, Df, A)"), Calls),
        (X.Module, Edit(Dispatch, "exported(M, F, A)", "exported(Ms, F, A)"), Calls),
        (X.Module, Edit(Dispatch, "exported(M, F, A)", "exported(M, F, 1)"), Calls),
        (X.Module, Edit(Dispatch, "apply(M, F, Args)", "apply(M, Df, Args)"), Calls),
        (X.Module, Edit(Dispatch, "true -> apply", "false -> apply"), Calls),
        (X.Module, Edit(Dispatch, "length(Args)", "length(Ms)"), Calls),
        (X.Module, Edit(Dispatch, "[X]).", "[X,X])."), Calls),
        (X.Module, Edit(Dispatch, "Args, A, Ms).", "Args, A+1, Ms)."), Calls),
        (X.Module, Edit(Dispatch, "Df, Args, length", "other, Args, length"), Calls),
        (X.Module, Edit(Dispatch, "Args, A, Ms).", "Args, A, Args)."), Calls),
        (X.Module, Edit(Dispatch, "false -> apply_cb(Ms,", "false -> apply_cb(Ms0,"), Calls),
        (X.Module, Edit(Dispatch, "apply_cb(Ms, F, Df, Args, A, Ms0)", "apply_cb(Ms, F, Df, Args, A+1, Ms0)"), Calls),
        (X.Module, Edit(Dispatch, "apply_cb(Ms0, Df", "apply_cb(Args, Df"), Calls),
        (X.Module, Edit(Dispatch, "A+1", "A+2"), Calls),
        (X.Module, Edit(Dispatch, "[F|Args]", "Args"), Calls),
        (X.Module, Validate, []),
        (X.Validate, Edit(Validate, "try do_validation", "try X, do_validation"), []),
        (X.Validate, Edit(Validate, "error:R:S", "C:R:S"), []),
        (X.Validate, Edit(Validate, "exit:R -> R end", "exit:R -> R after ok end"), []),
        (X.Validate, Edit(Validate, "; exit:R -> R", ""), []),
        (X.Validate, Edit(Validate, "do_validation", "do_something"), []),
        (X.Validate, Spaces, []),
        (X.Validate, Edit(Spaces, "H == 13", "H == 12"), [DirectOtpServiceNames.ExactCall]),
        (X.Validate, Edit(Empty, "== 0", "== 1"), [L.LengthCall])
    ];
}
