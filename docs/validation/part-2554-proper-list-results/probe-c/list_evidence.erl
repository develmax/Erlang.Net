-module(list_evidence).
-export([one/1,pair/1,filtered/1,improper/2]).
one(X) -> case lists:reverse(X) of [{k,V}] -> {ok,V}; _ -> error end.
pair(X) -> case lists:reverse(X) of [{_,V}] -> V; _ -> missing end.
filtered(X) -> case select(X) of [] -> empty; Other -> Other end.
select(X) -> lists:filter(fun(V) -> is_atom(V) end,X).
improper(X,T) -> case lists:reverse(X,T) of [{k,V}] -> V; _ -> missing end.
