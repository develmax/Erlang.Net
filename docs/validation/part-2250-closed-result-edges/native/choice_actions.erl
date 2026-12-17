-module(choice_actions).
-export([push/3,drop/2,keys/1]).
push(K,T,E) -> append(search(K,T),E).
drop(K,T) -> trim(search(K,T)).
keys(T) -> ets:foldl(fun({K,_},A) -> [K|A] end,[],T).
search(K,T) ->
    case ets:lookup(T,K) of
        [{K,V}] -> {ready,V};
        [] -> missing
    end.
append({ready,{N,Q}},Item) ->
    {N+2,queue:in(Item,Q)};
append(missing,Item) ->
    mark(Item),
    {2,queue:from_list([Item])}.
mark(X) -> put(mark,X).
trim({ready,{N,Q}}) ->
    {_,Rest}=queue:split(1,Q),
    drain(fun({P,R})->P!{R,discard} end,N-1,Rest),
    N-1;
trim(missing) -> 0.
drain(F,_,Q) -> lists:foreach(F,queue:to_list(Q)).
