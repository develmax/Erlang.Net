-module(captured_difference).
-export([run/2,plain/5]).
run(a,Inputs) ->
    Zed = maps:get(z,Inputs),
    Rows = maps:get(rows,Inputs),
    Avoid = maps:get(skip,Inputs),
    {done, maps:fold(fun(K,Vs,A)->add(K, Vs -- Avoid, Zed, A) end, [], Rows)};
run(_,_) -> other.
plain(K,Vs,A,Avoid,Zed) -> add(K,Vs -- Avoid,Zed,A).
add(K,Vs,Zed,A) -> [{K,Vs,Zed}|A].
