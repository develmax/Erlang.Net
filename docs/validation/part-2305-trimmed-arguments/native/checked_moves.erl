-module(checked_moves).
-export([run/3,finish/2]).
run([_|_]=Xs,Src,Env) ->
    Changes=collect(Xs,Env),
    checked_moves:finish(translate(Src,Env),Changes).
collect(Xs,Env) -> {Xs,Env}.
translate(Src,Env) -> {Src,Env}.
finish(A,B) -> {A,B}.
