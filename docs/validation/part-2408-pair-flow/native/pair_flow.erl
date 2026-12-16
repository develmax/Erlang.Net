-module(pair_flow).
-export([run/2,unknown/2]).
run(X,P) ->
    {I,K}=split(X),
    case check(I,P) of
        {ok,V}->finish(K,adapt(P),V);
        {error,_}=E->E
    end.
unknown(X,P) ->
    {I,K}=unsafe(X),
    case check(I,P) of
        {ok,V}->finish(K,adapt(P),V);
        {error,_}=E->E
    end.
unsafe(X)->X.
split({item,K,V}) -> {V,K};
split(X) -> {X,default}.
check(X,P) -> maps:get(X,P).
adapt(P) -> maps:size(P).
finish(K,N,V) -> {K,N,V}.
