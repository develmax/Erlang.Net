using T = DirectOtpTraversalNames;

internal static class DirectOtpManagerFixtures
{
    private const string Process = "run(X) -> get(X) =/= undefined.";
    private const string Projection = "run(X) -> [{K,V} || [K,V] <- X].";
    private const string Local = "run(X) -> lists:map(fun pair/1,X).\npair(A) -> {A, A}.";
    private const string Caught = "run(X) -> catch report(X).\nreport(X) -> throw(X).";
    private const string Shift = "run(X) -> (X bsr 3) band 31.";
    private const string Get = "erlang:get/1";
    private const string Map = "lists:map/2";
    private const string Raise = "erlang:raise/3";
    private const string And = "erlang:band/2";
    private const string Right = "erlang:bsr/2";
    private const string Unavailable = "mnesia_kernel_sup:supervisor_timeout/1";

    internal static readonly (string Source, string[] Imports, bool Fingerprint)[] Accept =
    [
        (Process, [Get, T.ExactComparison], false),
        (Projection, [T.ErrorCall], false),
        (Local, [Map], true),
        (Caught, [Raise], false),
        (Shift, [And, Right], false),
        ("run(X) -> get(X).", [Get], false),
        ("run(X) -> [Y || [Y] <- X].", [T.ErrorCall], false),
        ("run(X) when is_list(X) -> [run(Y) || Y <- X], ok; run(_) -> ok.", [T.ErrorCall], false),
        ("run(X) -> X / 2.", [], false),
        ("run(X) -> not X.", [], false),
        ("run(X) -> ets:update_counter(X,item,2).", ["ets:update_counter/3"], false)
    ];

    internal static readonly (string Source, string[] Imports, bool Fingerprint)[] Reject =
    [
        (Process, [T.ExactComparison], false),
        (Projection, [T.ErrorCall, Get], false),
        (Local, [Map], false),
        (Caught, [Raise, Get], false),
        (Shift, [And], false),
        (Shift, [Right], false),
        (Shift, [And, Right, Raise], false),
        (Process, [Get], true),
        ("run(X) -> lists:map(fun erlang:trunc/1,X).", [Map], true),
        ("run(X) -> lists:map(fun(A) -> A end,X).", [Map], true),
        ("run(X) -> lists:map(fun pair/2,X).\npair(A,B) -> {A,B}.", [Map], true),
        ("run(X) -> lists:map(fun add/1,lists:map(fun add/1,X)).\nadd(A) -> A.", [Map], true),
        ("run(X) -> [Y || [Y | _] <- X].", [T.ErrorCall], false),
        ("run(X) -> [Y || [Y, Y] <- X].", [T.ErrorCall], false),
        ("run(X) -> [Y || [Y, _] <- X].", [T.ErrorCall], false),
        ("run(X) -> [Y || [Y] <- X, is_list(Y)].", [T.ErrorCall], false),
        ("run(X) -> [X || [Y] <- X].", [T.ErrorCall], false),
        ("run(X) -> [Y || [Y] <- X, Z <- X].", [T.ErrorCall], false),
        ("run(X) -> [get(Y) || [Y] <- X].", [T.ErrorCall, Get], false),
        ("run(X) -> [run(X) || Y <- X], ok.", [T.ErrorCall], false),
        ("run(X) -> [run(Y) || Y <- X], ok.", [T.ErrorCall], false),
        ("run(X) when is_list(X) -> [run(Y) || Y <- X], get(X).", [T.ErrorCall, Get], false),
        ("run(X) when is_list(X) -> [run(Y) || Y <- X, is_atom(Y)], ok.", [T.ErrorCall], false),
        ("run(X) -> [get(Y) || Y <- X], ok.", [T.ErrorCall, Get], false),
        ("run(X) -> mnesia_kernel_sup:supervisor_timeout(X).", [Unavailable], false),
        ("run(X) -> catch X.", [], false),
        ("run(X) -> catch value(X).\nvalue(X) -> X.", [Raise], false),
        ("run(X) -> X bsl 2.", ["erlang:bsl/2"], false),
        ("run(X) -> X bxor 1.", ["erlang:bxor/2"], false),
        ("run(X) -> ets:insert_new(X,{item,0}).", ["ets:insert_new/2"], false)
    ];
}
