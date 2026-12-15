-module(record_exit).
-export([close/2,run/1]).
-record(ctx,{m,a,b}).
run(#ctx{}=C) -> invoke(C).
invoke(#ctx{m=M,a=A,b=B}) -> M:append(A,B).
close(done,#ctx{m=M,a=A,b=B}) ->
    mark(self()),
    keep(A),
    M:append(A,B);
close(_,#ctx{}) -> ok.
mark(P) -> put(last,P).
keep(V) -> put(value,V).
