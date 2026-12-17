-module(partial_callbacks).
-export([pair/2,fold/2,open/2,same/2]).
pair(L,K) -> A=lists:map(fun({X,Y})-> {Y,X} end,L), lists:map(fun({X,Y})-> {X,Y,K} end,A).
fold(L,K) -> A=lists:foldl(fun({X,Y},Acc)-> [{Y,X}|Acc] end,[],L), lists:map(fun({X,Y})-> {X,Y,K} end,A).
open(L,K) -> A=lists:map(fun(X)-> {X,X} end,L), lists:map(fun({X,Y})-> {X,Y,K} end,A).
same(L,K) -> A=lists:map(fun({X,Y})-> {Y,X,K} end,L), lists:map(fun({X,Y,Z})-> {X,Y,K,Z} end,A).
