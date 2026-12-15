-module(unique_acc).
-export([start/2,insert/2,ensure/2,wrong/3]).
-record(store,{items=#{},seen=[],prev=empty}).
start(Keys, D) -> add(Keys,#store{items=D}).
add(Keys,#store{items=M}=S) ->
    Result=lists:foldl(fun(Key, Acc) ->
        false = maps:is_key(Key, Acc),
        maps:put(Key, 0, Acc)
    end, M, Keys),
    S#store{items=Result}.
insert(K,M) ->
    false = maps:is_key(K,M),
    maps:put(K,marker,M).
ensure(K,M) ->
    true = maps:is_key(K,M),
    maps:put(K,changed,M).
wrong(K,M,N) ->
    false = maps:is_key(K,M),
    maps:put(K,another,N).
