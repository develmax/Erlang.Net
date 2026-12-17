-module(level_value).
-export([start/4]).
start(Kind,N,L,R) ->
    forward(Kind,N,L-N,length(R)).
forward(a,N,M,K) -> a(N-1,M,K);
forward(b,N,M,K) -> b(N-1,M,K).
a(X,Y,0) when Y > 0 -> {done,[64+X+Y]};
a(X,0,0) -> {done,[0+X]};
a(X,Y,N) when N > 0 -> {more,[0+X+Y]}.
b(X,Y,0) when Y > 0 -> {done,[192+X+Y]};
b(X,0,0) -> {done,[128+X]};
b(X,Y,N) when N > 0 -> {more,[128+X+Y]}.
