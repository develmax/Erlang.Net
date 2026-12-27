using N = DirectOtpNames;
using S = DirectOtpServiceNames;
using T = DirectOtpTraversalNames;

internal static class DirectOtpServiceFixtures
{
    private const string Numeric = "run(X) -> V = X * 3 + 1, if V < 0 -> 0; true -> V end.";
    private const string Project = "run(X) -> [Y] = [proplists:get_value(K,X,D) || {K,D} <- [{allow,true}]], Y.";
    private const string Bound = "run(X) when is_atom(X) -> X.";
    private const string Call = "run(X) -> timer:seconds(X).";
    private const string Read = "run(X) -> maps:get(level,X).";
    private const string Visit = "run(X) -> [persistent_term:put({test,M},ok) || M <- X], ok.";
    private const string Install = "run(X) -> gen_event:add_handler(target,X,[]).";
    private const string Multiply = "erlang:*/2";
    private const string Plus = "erlang:+/2";
    private const string Seconds = "timer:seconds/1";
    private const string Put = "persistent_term:put/2";

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        (Numeric, [Multiply, Plus]),
        (Project, [S.PropertyCall]),
        (Bound, []),
        (Call, [Seconds]),
        (Read, [S.PrimitiveMapGet]),
        (Visit, [Put, T.ErrorCall]),
        (Install, [S.InstallHandler]),
        ("run(-1) -> -1; run(X) -> [X] ++ X.", []),
        ("run(X) -> ok = X, ok.", [])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        (Numeric, [Multiply]),
        (Numeric, [Plus]),
        (Project, []),
        (Bound, [N.IntegerGuardMfa]),
        (Call, []),
        (Read, [S.SourceMapGet]),
        (Visit, [T.ErrorCall]),
        (Install, []),
        ("run(X) -> supervisor:start_link({local,X},?MODULE,[]).", [S.StartSupervisor]),
        ("run(X) -> supervisor:start_link({local,X},X,[]).", [S.StartSupervisor]),
        ("run(X) -> gen_event:add_handler(X,?MODULE,[]).", [S.InstallHandler]),
        ("run(X) -> gen_event:add_handler(X,other,[]).", [S.InstallHandler]),
        ("run(X) -> diameter_transport_sup:start_child(X,?MODULE).", ["diameter_transport_sup:start_child/2"]),
        ("run(X) -> et:trace_me(1,X,X,label,[]).", ["et:trace_me/5"]),
        ("run(X) -> gb_trees:balance(X).", ["gb_trees:balance/1"]),
        ("run(X) -> timer:sleep(X).", ["timer:sleep/1"]),
        ("run(X) -> X:seconds(1).", [Seconds]),
        ("run(X) -> X div 2.", ["erlang:div/2"]),
        ("run(X) -> X ++ [x].", [S.AppendCall]),
        ("run(X) -> if X < 0 -> 0 end.", []),
        ("run(X) -> [Y || Y <- X].", []),
        ("run(X) -> [persistent_term:put(X,Y) || Y <- X, is_atom(Y)], ok.", [Put, T.ErrorCall]),
        ("run(X) -> [persistent_term:put(X,Y) || {Y} <- X], ok.", [Put, T.ErrorCall]),
        ("run(X) -> [persistent_term:put(X,X) || X <- X], ok.", [Put, T.ErrorCall]),
        ("run(X) -> [proplists:get_value(K,X,D) || {K,D} <- X].", [S.PropertyCall]),
        ("run(X) -> [proplists:get_value(D,X,K) || {K,D} <- [{a,b}]].", [S.PropertyCall]),
        ("run(X) -> [proplists:get_value(K,X,D) || {K,D} <- [a,b]].", [S.PropertyCall]),
        ("run(X) -> [proplists:get_value(K,X,D) || {K,D} <- [{a,b}], is_atom(K)].", [S.PropertyCall]),
        ("run(X) -> setelement(1,X,y).", []),
        ("run(X) -> begin X, ok end.", []),
        ("-compile({inline,[run/1]}).\nrun(X) -> X.", []),
        ("-compile(export_all).\nrun(X) -> X.", [])
    ];
}
