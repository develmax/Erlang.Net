-module(captured_types).
-export([filter/2,open/2,pred/1,both/2,conditional/2]).
filter(K,L) when is_atom(K) -> lists:filter(fun({X,_}) -> X =:= K end,L).
open(K,L) -> lists:filter(fun({X,_}) -> X =:= K end,L).
pred(K) when is_integer(K) -> fun(X)-> X > K end.
both(K,L) when is_atom(K) -> lists:filter(fun({X,_})-> X =/= K end,L).
conditional(K,L) -> V=case K of {known,A} when is_atom(A)-> A; _ -> K end, lists:filter(fun({X,_})-> X =:= V end,L).
