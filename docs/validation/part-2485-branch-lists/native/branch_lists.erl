-module(branch_lists).
-export([run/1,unchecked/2,measured/2]).
-record(state,{rows}).
run(Key) ->
    try id(Key) of
        K ->
            Items = [a,b,c],
            [erlang:put(K,I) || I <- Items],
            done
    catch error:_ -> error end.
unchecked(Key,Items) ->
    try id(Key) of
        K ->
            [erlang:put(K,I) || I <- Items],
            done
    catch error:_ -> error end.
measured(L,S=#state{}) ->
    put(size,length(L)),
    S#state{rows=[id(I) || {I,_} <- L]}.
id(I) -> I.
