-module(column_boundaries).
-export([rows/1,head/1,guarded/2,outer/1,divide/1,edge/1,alias/1,match/2,exact/1]).
rows([A,B|R]) when is_atom(A), is_integer(B) -> {A,B+3,R};
rows([X,Y|T]) -> {Y,X,T};
rows([Only]) -> {one,Only};
rows(_) -> other.
head([A|_]) when is_integer(A), A < 3 -> A+6;
head([B|_]) -> {two,B};
head(_) -> other.
guarded({slot,A},A) when is_integer(A) -> A + 1;
guarded({slot,B},C) -> {B,C};
guarded(_,_) -> other.
outer({key,{key,A}}) when is_integer(A), A >= 0 -> A - 1;
outer({key,{key,B}}) -> B;
outer({key,Alt}) -> {alt,Alt};
outer(X) -> {miss,X}.
divide({slot,A}) when is_integer(A), 50 div A > 0 -> 50 div A;
divide({slot,B}) when is_float(B) -> {number,B};
divide({slot,C}) -> {rest,C};
divide(_) -> other.
edge({slot,A}) when is_integer(A), A > 9223372036854775807 -> A - 5;
edge({slot,B}) -> {other,B};
edge(_) -> other.
alias(Pair={slot,A}) when is_integer(A) -> {Pair,A};
alias({slot,B}) -> B;
alias(_) -> other.
match(X,{a,X}) -> equal;
match(X,{a,B}) -> {X,B};
match(_,_) -> other.
exact({key,1,X}) when is_integer(X) -> X+1;
exact({key,1,Y}) -> Y;
exact({key,1.0,Z}) -> {float,Z};
exact(_) -> other.

