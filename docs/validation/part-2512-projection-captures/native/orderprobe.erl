-module(orderprobe).
-export([head/2,step/3,step2/3,nested/4,plain/4]).
head(X,{A,B,C}) -> fun(Y)->B:C(X,A,Y) end.
step(M,P,D) -> {A,B}=P, fun() -> M:join(A,B,D) end.
step2(M,P,D) -> {Z,A}=P, fun() -> M:join(Z,A,D) end.
nested(M,P,D,K) -> case K of first -> {ok,fun()->M:join(P,D) end}; last -> {A,B}=P,{ok,fun()->M:join(A,B,D) end} end.
plain(M,P,D,K) -> case K of first -> {ok,fun()->M:join(P,D) end}; last -> {C,B,A}=P,{ok,fun()->M:join(C,B,A,D) end} end.
