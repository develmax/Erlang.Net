using N = DirectOtpNames;
using R = DirectOtpServerNames;
using T = DirectOtpTraversalNames;

internal static class DirectOtpServerFixtures
{
    private const string Prefix = "run(X) -> lists:prefix([ok], X).";
    private const string CompareNode = "run(X) when node(X) =/= node() -> remote; run(_) -> local.";
    private const string Key = "run(X) -> maps:is_key(domain,X).";
    private const string GetDefault = "run(X) -> maps:get(opts,X,[]).";
    private const string Notify = "run(X) -> X ! {update,X}, ok.";
    private const string Guard = "run(X) when is_pid(X) orelse is_list(X) -> true; run(_) -> false.";
    private const string BadArgument = "run(X) -> erlang:error(badarg,[X]).";
    private const string PrefixCall = "lists:prefix/2";
    private const string Lookup = "ets:lookup/2";
    private const string Protected = "run(X) -> try ets:lookup(X,key) of [Item] -> Item catch _:_ -> undefined end.";
    private const string Project = "run(X) -> [{tag,P} || {_,P} <- X, P =/= undefined].";

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        (Prefix, [PrefixCall]),
        (CompareNode, [R.SelfNode, R.TermNode]),
        (Key, [R.PrimitiveIsKey]),
        (GetDefault, [T.ErrorCall]),
        (Notify, []),
        (Guard, []),
        (BadArgument, [N.ErrorMfa]),
        (Protected, [Lookup]),
        ("run(X) -> #{id=>X,start=>{start,X}}.", []),
        ("run(X) -> ok = X.", []),
        ("run(X) when X == active -> ok; run(_) -> error.", []),
        ("run(X) -> [{tag,P} || {I,P} <- X, P =/= undefined].", [T.ErrorCall])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        (Prefix, []),
        (CompareNode, [R.SelfNode]),
        (CompareNode, [R.TermNode]),
        (Key, [R.SourceIsKey]),
        (GetDefault, [R.PrimitiveIsKey]),
        (Guard, [R.SelfNode]),
        (Notify, [R.SelfNode]),
        (BadArgument, []),
        (Protected, []),
        (Project, [T.ErrorCall]),
        ("run(X) -> X ! X.", []),
        ("run(X) -> erlang:send(X,{update,X}).", []),
        ("run(X) -> X ! {update,X}.", []),
        ("run(X) -> maps:get(X,X,[]).", [T.ErrorCall]),
        ("run(X) -> maps:get(key,X,ok).", [T.ErrorCall]),
        ("run(X) -> #{X=>ok}.", []),
        ("run(X) -> X#{id=>ok}.", []),
        ("run(X) -> erlang:error(badarg,[invalid]).", [N.ErrorMfa]),
        ("run(X) when node(X) =/= node(X) -> remote; run(_) -> local.", [R.SelfNode, R.TermNode]),
        ("run(X) when node() =/= node(X) -> other; run(_) -> local.", [R.SelfNode, R.TermNode]),
        ("run(X) -> supervisor:start_link(other,X).", [R.AnonymousSupervisor]),
        ("run(X) -> supervisor:start_link(?MODULE,X).", [R.AnonymousSupervisor]),
        ("run(X) -> gen_server:start_link({local,X},?MODULE,[],[]).", [R.StartServer]),
        ("run(X) -> gen_server:start_link({local,X},X,[],[]).", [R.StartServer]),
        ("run(X) -> try ets:lookup(X,key) of Y -> Y catch error:_ -> undefined end.", [Lookup]),
        ("run(X) -> try ets:lookup(X,key) of Y -> Y catch _:_ -> other(X) end.\nother(X) -> X.", [Lookup]),
        ("run(X) -> try ets:lookup(X,key) of Y -> Y catch _:_ -> error after ok end.", [Lookup]),
        ("run(X) -> try lists:prefix([ok],X) of Y -> Y catch _:_ -> error end.", [PrefixCall]),
        ("run(X) -> [I || {I,P} <- X, P =/= undefined].", [T.ErrorCall]),
        ("run(X) -> [I || {I,P} <- X, P =:= P].", [T.ErrorCall]),
        ("run(X) -> [{I,P} || {I,P} <- X, P =/= undefined].", [T.ErrorCall]),
        ("run(X) -> [{tag,P} || {I,P} <- X].", [T.ErrorCall]),
        ("run(X) -> [F(X) || {F,P} <- X].", [T.ErrorCall]),
        ("run(X) -> ets:foldl(fun lists:append/2,[],X).", [R.Fold]),
        ("run(X) -> rpc:call(X,ets,lookup,[]).", ["rpc:call/4"]),
        ("run(X) -> application:stop(X).", ["application:stop/1"])
    ];
}
