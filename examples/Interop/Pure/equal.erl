-module(query).
-export([run/1]).
run(Xs) -> [X * -3 || X <- Xs, X =:= -2].
