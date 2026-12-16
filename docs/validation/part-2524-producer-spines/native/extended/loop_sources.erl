-module(loop_sources).
-export([run/1,open/1,either/2,tuple/1,binary/1,keys/1,suffix/2]).
run(Xs) -> project(produce(Xs)).
produce(Xs) -> lists:reverse(Xs).
project(Ys) -> [pair(Y) || Y <- Ys].
pair(Y) -> {y,Y}.
open(Xs) -> [pair(X) || X <- Xs].
either(true,Xs) -> mixed(produce(Xs));
either(false,Xs) -> mixed(Xs).
mixed(Xs) -> [pair(X) || X <- Xs].
tuple(T) -> project(tuple_to_list(T)).
binary(B) -> project(binary_to_list(B)).
keys(M) -> project(maps:keys(M)).
suffix(Xs,T) -> appended(lists:reverse(Xs,T)).
appended(Xs) -> [pair(X) || X <- Xs].
