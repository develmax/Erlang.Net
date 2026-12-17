-module(cons_moves).
-export([pair/2,fail/2,with_tail/3,retained/2,shared/2]).
pair(A,B) -> emit(pair,[A,B],[]).
fail(A,B) -> erlang:error(badarg,[A,B]).
with_tail(A,B,T) -> [A,B|T].
retained(A,B) -> emit(B,[A,B],A).
shared(A,B) -> emit([A,B],A,B).
emit(A,B,C) -> {A,B,C}.
