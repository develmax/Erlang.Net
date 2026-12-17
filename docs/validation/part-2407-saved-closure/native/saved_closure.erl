-module(saved_closure).
-export([run/3]).
run(X,L,Z) ->
    result(lists:foldl(fun(I,A) -> [combine(X,L,Z,I)|A] end, [], items(L))).
combine(X,L,Z,I) -> {X,L,Z,I}.
items(L) -> lists:reverse(L).
result(L) -> {ok,L}.
