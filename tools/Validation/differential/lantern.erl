-module(lantern).
-export([value/0]).
value() -> case <<5,9>> of <<N:8,M:8>> when M > N -> {N,M} end.
