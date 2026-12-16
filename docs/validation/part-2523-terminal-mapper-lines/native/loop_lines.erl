-module(loop_lines).
-export([run/2,open/2]).
run(Flag,X) -> choose(Flag,[X,X]).
choose(true,Xs) ->
    [lists:reverse(X)
     || X <- Xs];
choose(false,Xs) ->
    [lists:sort(X)
     || X <- Xs].
open(true,Xs) ->
    [lists:reverse(X)
     || X <- Xs];
open(false,Xs) ->
    [lists:sort(X)
     || X <- Xs].
