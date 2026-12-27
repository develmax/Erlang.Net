internal static class DirectOtpLinkedFixtures
{
    internal const string StartChild = "supervisor:start_child/2";
    internal const string StartLink = "supervisor:start_link/3";
    internal const string Valid = "run(X) -> supervisor:start_child(s, child(X)).\nchild(X) -> #{id => X}.";

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        (Valid, []),
        (Valid, [StartLink]),
        (Valid, [StartLink, StartChild]),
        ("run(X) -> X:start_child(s, X).", [StartChild]),
        ("run(X) -> supervisor:X(s, X).", [StartChild]),
        ("run(X) -> supervisor:start_link({local,s}, X, []).", [StartLink]),
        ("run(X) -> supervisor:start_link({local,s}, missing, [X]).", [StartLink]),
        ("run(X) -> supervisor:restart_child(s, X).", ["supervisor:restart_child/2"]),
        ("run(X) -> supervisor:start_child(s, X()).", [StartChild]),
        ("run(X) -> supervisor:start_child(s, #{X => X}).", [StartChild]),
        ("run(X) -> supervisor:start_child(s, rec(X)).\nrec(X) -> rec(X).", [StartChild]),
        ("run(X) -> supervisor:start_child(s, a(X)).\na(X) -> b(X).\nb(X) -> a(X).", [StartChild]),
        ("run(X) -> hidden(X).\nhidden(X) -> supervisor:start_child(s,X).", [StartChild]),
        ("run(X) -> case supervisor:start_child(s,X) of {ok,Y} -> Y end.", [StartChild]),
        ("run(X) -> case X of ok -> supervisor:start_child(s,X); _ -> error end.", [StartChild]),
        ("run(a) -> supervisor:start_child(s,a); run(X) -> X.", [StartChild]),
        ("-compile(export_all).\nrun(X) -> supervisor:start_child(s,X).", [StartChild])
    ];
}
