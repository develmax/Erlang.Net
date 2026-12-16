-module(loop_exits).
-export([run/2,open/2,choose/2]).
run(Flag,X) -> choose1(Flag,[X,X]).
choose1(true,Xs) -> [erlang:abs(X) || X <- Xs];
choose1(false,Xs) -> [erlang:round(X) || X <- Xs].
open(Flag,Xs) -> choose(Flag,Xs).
choose(true,Xs) -> [erlang:abs(X) || X <- Xs];
choose(false,Xs) -> [erlang:round(X) || X <- Xs].
