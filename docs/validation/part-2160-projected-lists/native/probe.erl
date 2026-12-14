-module(probe).
-export([f/1]).
f(X) when X < 1 -> X;
f(_) -> ok.
