-module(direct_lambdas).
-export([bound/1,create/2,escape/1,captured/2,wrong/0]).
bound(A) -> F=fun(X) -> {value,X} end, {F(A),F(next)}.
create(L,B) -> Make=fun(P) -> fun(X)-> {P,X} end end,
    case B of true -> lists:map(Make(left), L); false -> lists:map(Make(right), L) end.
escape(V) -> F=fun(X) -> X end, {F(V),F}.
captured(A,B) -> F=fun(X)-> {A,X} end, F(B).
wrong() -> F=fun(X)-> X end, F().
