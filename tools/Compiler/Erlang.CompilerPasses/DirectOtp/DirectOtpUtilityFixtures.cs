using U = DirectOtpUtilityNames;

internal static class DirectOtpUtilityFixtures
{
    private const string Request = "run(X) -> req(X).\nreq(X) -> receive {X,Reply} -> Reply end.";
    private const string Grow = "run(X) -> new_key(X,X,0,X,X).\nnew_key(_,R,_,_,_) -> trunc(R * 10).";
    private const string Multiply = "erlang:*/2";
    private const string Prefix = "run(<<\"0\"/utf8, _/utf8, _/binary>>) -> yes; run(_) -> no.";
    private const string Split = "run(X) -> string:split(X, ~\".\", all).";
    private const string SplitCall = "string:split/3";
    private const string Draw = "run(X) -> rand:uniform(X).";
    private const string UniformCall = "rand:uniform/1";

    internal static readonly (string Module, string Source, string[] Imports)[] Accept =
    [
        (U.NameServer, Request, []),
        (U.Environment, Grow, [Multiply]),
        (U.Environment, Draw, [UniformCall]),
        (U.Versions, Prefix, []),
        (U.Versions, Split, [SplitCall]),
        (U.Versions, "run(_) -> ~\"0.0\".", [])
    ];

    internal static readonly (string Module, string Source, string[] Imports)[] Reject =
    [
        (U.Versions, Request, []),
        (U.NameServer, "run(X) -> receive {X,Reply} -> Reply end.", []),
        (U.NameServer, "run(X) -> req(X).\nreq(X) -> receive {X,V} when is_atom(V) -> V end.", []),
        (U.NameServer, "run(X) -> req(X).\nreq(X) -> receive X -> ok end.", []),
        (U.NameServer, "run(X) -> req(X).\nreq(X) -> receive {X,V} -> V after 0 -> no end.", []),
        (U.Environment, "run(X) -> trunc(X * 10).", [Multiply]),
        (U.Environment, "run(X) -> new_key(X,X,0,X,X).\nnew_key(_,R,_,_,_) -> trunc(R * 2).", [Multiply]),
        (U.Environment, "run(X) -> new_key(X,X,0,X,X).\nnew_key(R,_,_,_,_) -> trunc(R * 10).", [Multiply]),
        (U.Environment, Draw, []),
        (U.Versions, Draw, [UniformCall]),
        (U.Versions, Split, []),
        (U.Versions, Split, [SplitCall, UniformCall]),
        (U.Versions, "run(_) -> ~\"abcd\".", []),
        (U.Versions, "run(_) -> ~\"å\".", []),
        (U.Versions, "run(<<\"00\"/utf8, _/utf8, _/binary>>) -> yes; run(_) -> no.", []),
        (U.Versions, "run(<<\"0\"/utf8, X/utf8, _/binary>>) -> X; run(_) -> no.", []),
        (U.Versions, "run(<<\"0\"/utf8, _/utf8, Rest/binary>>) -> Rest; run(_) -> no.", [])
    ];
}
