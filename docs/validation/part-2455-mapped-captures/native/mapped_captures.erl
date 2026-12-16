-module(mapped_captures).
-export([run/3,wide/4,other/3,via/3,via_alt/3,dynamic/4]).
run(Xs,A,B) -> [combine(element(2,X),A,B) || X <- Xs].
wide(Xs,A,B,C) -> [combine(element(1,X),A,B,C) || X <- Xs].
other(Xs,A,B) -> [combine(element(2,X),B,A) || X <- Xs].
combine(X,A,B) -> put(seen,X), {X,A,B}.
combine(X,A,B,C) -> {X,A,B,C}.
via(Xs,A,B) -> apply_all(fun combine/3,Xs,A,B).
via_alt(Xs,A,B) -> apply_all(fun reverse/3,Xs,A,B).
reverse(X,A,B) -> {B,A,X}.
apply_all(F,Xs,A,B) -> [F(X,A,B) || X <- Xs].
dynamic(F,Xs,A,B) -> [F(X,A,B) || X <- Xs].
