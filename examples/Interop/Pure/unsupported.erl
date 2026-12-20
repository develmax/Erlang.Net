-module(query).
-export([run/1]).
run(Xs) -> [self() || X <- Xs].
