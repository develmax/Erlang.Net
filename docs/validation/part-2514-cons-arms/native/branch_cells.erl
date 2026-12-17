-module(branch_cells).
-export([run/2,simple/2,fixed/1,plain/2]).
run({packet,V},C) -> run(V,C);
run([X],C) -> [first(X,C)];
run([X|Xs],C) -> [first(X,C),second(Xs,C)].
simple({box,V},C) -> simple(V,C);
simple([X|Xs],C) -> [first(X,C),second(Xs,C)].
fixed(Xs) -> run_fixed(Xs,[]).
run_fixed({packet,V},C) -> run_fixed(V,C);
run_fixed([X],C) -> [first(X,C)];
run_fixed([X|Xs],C) -> [first(X,C),second(Xs,C)].
plain([X],C) -> [first(X,C)];
plain([X|Xs],C) -> [first(X,C),second(Xs,C)].
first(X,C) -> put(order,[first|get(order)]),{X,C}.
second(X,C) -> put(order,[second|get(order)]),{X,C}.
