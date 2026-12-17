-module(closure_groups).
-export([pair/1,alias/1,second/2,group/1,wrap/1,keep/1,one/1,two/1]).
pair(A) -> send(fun(X) -> {a,X} end,fun(X) -> {b,X} end,A).
alias(A) -> feed(fun(X) -> {A,X} end,fun(Y) -> {Y,A} end).
second(A,B) -> T=fun(X) -> {B,X} end, send(A,fun one/1,T).
group(A) -> feed(A,[fun one/1,fun two/1]).
wrap(T) -> F=fun(K) -> {T,K} end, lists:map(fun(X) -> F(X) end,[1,2]).
keep(A) -> F=fun(X) -> {A,X} end, R=lists:last(A), feed(F,fun(Y) -> {R,Y} end).
one(X) -> {one,X}.
two(X) -> {two,X}.
send(A,B,C) -> {A,B,C}.
feed(A,B) -> {A,B}.
