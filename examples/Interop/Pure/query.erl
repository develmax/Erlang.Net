-module(query).
-export([run/1]).
run(Xs) -> [X * 2 || X <- Xs, X > 0].
