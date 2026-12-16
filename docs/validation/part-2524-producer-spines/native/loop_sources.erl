-module(loop_sources).
-export([run/1,open/1,either/2]).
run(Xs) -> project(produce(Xs)).
produce(Xs) -> lists:reverse(Xs).
project(Ys) -> [pair(Y) || Y <- Ys].
pair(Y) -> {y,Y}.
open(Xs) -> [pair(X) || X <- Xs].
either(true,Xs) -> mixed(produce(Xs));
either(false,Xs) -> mixed(Xs).
mixed(Xs) -> [pair(X) || X <- Xs].
