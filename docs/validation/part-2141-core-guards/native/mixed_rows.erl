-module(mixed_rows).
-export([batch/1,project/1,wrap/1]).
batch(L)->{ok,route(L)}.
route([{node,N,I,J,V}|R])->Z=scan(V),[{node,N,I,J,Z}|route(R)];
route([])->[].
scan([{record,B}|Xs])->collect(B,Xs,[]);
scan([X|Xs])->[X|scan(Xs)];
scan([])->[].
collect([{emit,[X],Args,{f,M,A,I}}|Ys],Xs,Acc)->chunk(Acc)++[{f,M,A,I,X,{items,Args}}|collect(Ys,Xs,[])];
collect([X|Ys],Xs,Acc)->collect(Ys,Xs,[X|Acc]);
collect([],Xs,Acc)->chunk(Acc)++scan(Xs).
chunk([_|_]=Acc)->[{group,lists:reverse(Acc)}];
chunk([])->[].
project(Xs)->[N || {row,N} <- Xs].
wrap(L)->lists:map(fun(X)->{X,X} end,L).
