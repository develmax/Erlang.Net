-module(forwarded_limit).
-export([single/2,short/2,long/2]).
single(A,B) -> start(A,B,5).
short(A,B) -> run(A,B,3).
long(A,B) -> run(A,B,7).
start(A,B,Limit) -> loop(A,B,1,Limit).
run(A,B,Limit) -> loop(A,B,1,Limit).
loop(A,B,N,Max) ->
    case test(A,B) of
        {retry,yes} when N<Max ->
            save(2*N),
            loop(A,B,N+1,Max);
        Other -> Other
    end.
test(repeat,_) -> {retry,yes};
test(_,B) -> B.
save(X) -> put(attempt,X).
