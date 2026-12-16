-module(dead_spills).
-export([run/5,live/5]).
run(skip,_,_,From,To) ->
    erlang:put(get(key),[From,To]),
    finish(skipped);
run(pair,A,B,_,_) -> keep(A,B);
run(rest,A,B,C,D) -> rest(A,B,C,D).
live(skip,_,_,From,To) ->
    erlang:put(get(key),[From,To]),
    finish(From);
live(pair,A,B,_,_) -> keep(A,B);
live(rest,A,B,C,D) -> rest(A,B,C,D).
finish(X) -> {done,X}.
keep(A,B) -> {A,B}.
rest(A,B,C,D) -> [A,B,C,D].
