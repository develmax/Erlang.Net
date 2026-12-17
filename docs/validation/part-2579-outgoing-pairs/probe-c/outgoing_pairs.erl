-module(outgoing_pairs).
-export([wrap/5,send/4,chain/5,alias/4]).
wrap(A,B,C,D,E) -> take(E,{A,key,B,C},D).
send(A,P,C,M) -> P ! M, take(A,P,C).
chain(A,B,C,D,E) -> take(C,{A,key,B,D},E).
alias(A,P,C,M) -> P ! M, take(C,P,C).
take(A,B,C) -> {A,B,C}.
