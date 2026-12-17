-module(residual_ids).
-compile(inline).
-export([field/1,pair/2,key/1,joined/1,plain/1,two/1]).
field(L) -> lists:map(fun({X,_}) -> X end,L).
pair(L,P) -> lists:map(fun({X,_}) -> {P,X} end,L).
key(L) -> lists:map(fun({a,X}) -> X; ({b,Y}) -> Y end,L).
joined(L) -> lists:map(fun({a,X}) -> X; (Y) -> Y end,L).
plain(L) -> lists:map(fun(X) -> {ok,X} end,L).
two(L) -> {lists:map(fun({X,_}) -> X end,L),lists:map(fun({_,Y}) -> Y end,L)}.
