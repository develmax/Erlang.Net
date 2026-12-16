-module(mapped_spine).
-export([run/2,simple/2,compact/1]).
run(Vs,C) -> [[[tag,[prefix|C]],pair(X,C)] || X <- Vs].
simple(Vs,C) -> [[sep,pair(X,C)] || X <- Vs].
compact(Vs) -> compact(Vs,[]).
compact(Vs,C) -> [[[sep],pair(X,C)] || X <- Vs].
pair(X,C) -> put(order,[X|get(order)]),{X,C}.
