-module(known_targets).
-export([apply_value/2,split/2,through/2,dynamic/2,bad/1,wrap/1]).
apply_value(A,B) -> single(fun(X) -> {A,X} end,B).
single(F,B) -> F(B).
through(A,B) -> relay(fun(X) -> {A,X} end,B).
relay(F,B) -> inner(F,B).
inner(F,B) -> F(B).
split(a,B) -> multi(fun(X) -> {a,X} end,B);
split(b,B) -> multi(fun(X) -> {b,X} end,B).
multi(F,B) -> F(B).
dynamic(F,B) -> F(B).
bad(A) -> arity(fun() -> A end).
arity(F) -> F(key).
wrap(T) -> F=fun(K) -> {T,K} end, lists:map(fun(X) -> F(X) end,[1,2]).
