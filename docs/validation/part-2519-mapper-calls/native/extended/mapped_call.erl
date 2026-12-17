-module(mapped_call).
-export([run/2,closed/2,reverse/2,static_map/1,known/1]).
run(Vs,F) -> [F(X) || X <- Vs].
closed(Vs,Tag) ->
    F = fun(X) -> {Tag,X} end,
    [F(X) || X <- Vs].
reverse(Funs,A) -> [F(A) || F <- Funs].
static_map(Vs) ->
    F = fun(X) -> {plain,X} end,
    [F(X) || X <- Vs].
known(A) ->
    F = fun(X) -> {a,X} end,
    G = fun(X) -> {b,X} end,
    known([F],A) ++ known([G],A) ++ known([],A).
known(Fs,A) -> [F(A) || F <- Fs].
