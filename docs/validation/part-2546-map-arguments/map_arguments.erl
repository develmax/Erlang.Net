-module(map_arguments).
-export([middle/4,last/3,twice/3]).
middle(Seq,A,B,C) -> [row(A,X,C,B) || X <- Seq].
last(Seq,A,B) -> [row(A,B,X) || X <- Seq].
twice(Seq,A,B) -> [row(X,A,A,B) || X <- Seq].
row(A,B,C,D) -> {A,B,C,D}.
row(A,B,C) -> {A,B,C}.
