-module(later_lambdas).
-export([after_call/1,apply_pair/1,captured/1,escape/1,wrong/1]).
after_call(A) -> put(previous,A), F=fun() -> get(previous) end, {F(),F()}.
apply_pair(X) -> F=fun(A,G)-> G(A) end, {F(X,fun(A)-> {a,A} end),F(X,fun(B)-> {b,B} end)}.
captured(A) -> T=lists:last(A), F=fun(X)-> {T,X} end, F(v).
escape(A) -> put(previous,A), F=fun(X)-> X end, {F(A),F}.
wrong(A) -> put(previous,A), F=fun(X) -> X end, F().
