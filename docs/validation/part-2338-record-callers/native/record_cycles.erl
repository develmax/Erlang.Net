-module(record_cycles).
-export([run/2,route/2,unsafe/2,expose/0,escape/2]).
-record(cell,{key,tail}).
run(K,N) -> walk(#cell{key=K},N).
walk(S,0) -> finish(S);
walk(S,N) -> walk(S,N-1).
finish(#cell{key=K}) -> {ok,K}.
route(K,V) -> read_result(recover(#cell{key=K},V)).
recover(S,V) ->
    try
        true=V,
        S#cell{key=changed}
    catch error:_ -> S
    end.
read_result(#cell{key=K}) -> {seen,K}.
unsafe(K,N) -> mixed(#cell{key=K},N).
mixed(S,0) -> check(S);
mixed(_,1) -> mixed({other,wrong,[]},0);
mixed(S,N) -> mixed(S,N-1).
check(#cell{key=K}) -> {ok,K}.
expose() -> fun finish_open/1.
escape(K,V) -> finish_open(bad_return(#cell{key=K},V)).
bad_return(S,V) ->
    try true=V, S
    catch error:_ -> {other,bad,[]}
    end.
finish_open(#cell{key=K}) -> {open,K}.
