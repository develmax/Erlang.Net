-module(choice_domain).
-export([lookup/2,count/2,first/2,limit/3,both/3]).
lookup(K,D) ->
    {found,V}=search(K,D),
    V.
count(K,D) -> project(search(K,D)).
first(K,D) -> head(search(K,D)).
limit(K,D,Default) -> choose(Default,search(K,D)).
both(K,D,A) ->
    R=search(K,D),
    pass(A,R).
pass(A,V) -> choose(A,V).
search(K,D) ->
    case ets:lookup(D,K) of
        [{K,V}] -> {found,V};
        [] -> none
    end.
project({found,{N,_}}) -> N;
project(none) -> 42.
head({found,{_,Q}}) ->
    {P,_}=queue:head(Q),
    {item,P};
head(none) -> false.
choose(_,none) -> missing;
choose(D,_) -> D.
