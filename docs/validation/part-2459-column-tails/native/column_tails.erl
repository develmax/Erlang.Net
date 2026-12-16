-module(column_tails).
-export([run/1]).
run({wide,X,_,_,_}) -> run(X);
run({narrow,X,_}) -> run(X);
run({step,_,X,_}) -> run(X);
run({key,_,[],N}) -> out(N);
run({key,[],M,N}) -> out(M,N);
run({key,A,M,N}) -> out(A,M,N).
out(N) -> {one,N}.
out(M,N) -> {two,M,N}.
out(A,M,N) -> {three,A,M,N}.
