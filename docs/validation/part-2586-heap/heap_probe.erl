-module(heap_probe).
-export([bundle/1, nested/2, barrier/1, fork/2]).
bundle(X) -> [fun() -> X end].
nested(X,Y) -> {fun() -> X end,[fun() -> Y end]}.
barrier(X) -> F = fun() -> X end, N = erlang:phash2(X), {F,N}.
fork(B,X) -> F = fun() -> X end, case B of true -> [F]; false -> {F,no} end.
