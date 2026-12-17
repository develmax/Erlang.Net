-module(forwarded_moves).
-export([tail/1,trimmed/1,double/2,shift/2]).
tail(A) -> take3(erlang:term_to_binary(A),A,ok).
trimmed(A) -> {done,take3(erlang:term_to_binary(A),ok,A)}.
double(A,B) -> take4(erlang:term_to_binary(A),A,ok,B).
shift(A,B) -> take3(A,erlang:term_to_binary(B),ok).
take3(A,B,C) -> {A,B,C}.
take4(A,B,C,D) -> {A,B,C,D}.
