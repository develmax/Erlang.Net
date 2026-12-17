-module(stack_callback).
-export([choose/2,open/2,wrong/1,split/3,keep/2]).
choose(a,L) -> F=fun(V)-> {V,L} end, R=[F(I) || I <- L], {R,L};
choose(b,L) -> G=fun(V)-> {L,V} end, S=[G(I) || I <- L], {S,L}.
open(L,F) -> [F(I) || I <- L].
wrong(L) -> F=fun(X,Y)-> {X,Y,L} end, [F(I) || I <- L].
split(B,L,F) -> G=case B of true -> fun(V)-> {V,L} end; false -> F end, [G(I) || I <- L].
keep(L,K) -> F=fun(V)-> {V,K} end, R=[F(I) || I <- L], {R,K}.
