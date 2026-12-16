-module(retained_apply).
-export([run/4,keep/4,produce/2,store/4]).
run(A,B,M,V) ->
    R = M:produce(A,V),
    ?MODULE:store(A,R,B,[]),
    R.
keep(A,B,M,V) ->
    R = M:produce(A,V),
    ?MODULE:store(A,R,B,[]),
    B.
produce(A,V) -> {A,V}.
store(A,R,B,T) -> put(last,{A,R,B,T}).
