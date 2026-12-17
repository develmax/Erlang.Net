-module(projected_suffix).
-export([pair/1,outer/2,triple/2,live/1,reverse/1,acc/2,advance/2,fold/2,forward/2,dup/2,save/2,first/2,cons/1,pass/2,pass/3,pass/4]).
acc(L,S) -> lists:foldl(fun({A,B},C) -> pass(B,A,C) end,S,L).
advance(L,S) -> lists:foldl(fun({A,B},C) -> pass(A,B,C) end,S,L).
fold({A,B},C) -> pass(B,A,C).
forward({A,B},C) -> pass(A,B,C).
dup({A,B},C) -> pass(B,C,C,A).
pair({A,B}) -> pass(A,B).
outer(X,{A,B}) -> pass(X,A,B).
triple(X,{A,B,C}) -> pass(X,A,B,C).
live(T={A,B}) -> pass(A,B,T).
reverse({A,B}) -> pass(B,A).
first({A,B},V) -> {pass(A,B),V}.
cons(L) -> lists:map(fun({A,B})-> pass(A,B) end,L).
save(V,{A,B}) -> {pass(A,B),V}.
pass(A,B) -> {A,B}.
pass(A,B,C) -> {A,B,C}.
pass(A,B,C,D) -> {A,B,C,D}.
