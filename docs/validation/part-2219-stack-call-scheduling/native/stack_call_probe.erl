-module(stack_call_probe).
-export([mid/2,last/3,many/4,same/2,first/3,project/2,partial/2,render/1]).
mid({K,Pairs},D) -> dict:store(K,[V || {_,V} <- Pairs],D).
last(K,D,L) -> pack(K,D,lists:reverse(L)).
many(K,D,L,V) -> pack(K,D,lists:reverse(L),V).
same(K,L) -> pack(K,lists:reverse(L),K).
first(K,L,D) -> pack(lists:reverse(L),K,D).
project({K,_}=Pair,D) -> pack(lists:keyfind(K,1,D),Pair,D).
partial(Key,Value) -> case read(Key) of {item,V} -> {ok,pack(V,Value,[])}; Other -> Other end.
read(K) -> get(K).
pack(A,B,C) -> {A,B,C}.
pack(A,B,C,D) -> {A,B,C,D}.
render(S) -> X=lists:reverse(S), lists:flatten(io_lib:format("~p~p",[lists:reverse(X),X])).
