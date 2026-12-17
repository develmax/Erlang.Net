-module(return_edges).
-export([tag/1,fallback/2,filtered/1,shared/1,protected/1]).
tag(X) -> case get(X) of {error,_} -> undefined; V -> V end.
fallback(X,D) -> case get(X) of undefined -> D; V -> V end.
filtered(X) -> case select(X) of [] -> empty; Other -> Other end.
select(X) -> lists:filter(fun(V) -> is_atom(V) end,X).
shared(X) -> case get(X) of {error,_} -> undefined; V -> V end =:= ok.
protected(F) -> case catch F() of {'EXIT',_} -> none; V -> V end.
