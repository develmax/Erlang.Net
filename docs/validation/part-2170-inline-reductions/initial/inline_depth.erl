-module(inline_depth).
-export([run/1,other/2,unary/1,go/0,repeat/1,choose/1,construct/1,add/1,complex/1]).
-compile({inline,[{mid,1},{leaf,1}]}).
run(A) -> mid(A).
mid(A) -> leaf(A).
leaf(A) -> {ok,A}.
other(A,B) -> {A,B}.
unary(A) -> A.
go() -> ok.
repeat([H|T]) -> {H,T}.
choose(X) -> case X of 1 -> yes; _ -> no end.
construct(A) -> {a,leaf(A)}.
add(A) -> A + 1.
complex(A) -> [B,C|Rest]=A, [begin leaf(B) end,C | Rest].

