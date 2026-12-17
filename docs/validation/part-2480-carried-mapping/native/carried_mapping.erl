-module(carried_mapping).
-export([run/2,init/1,three/3,four/4,five/5]).
run(K,[X|T]) -> [map(K,X) | run(K,T)];
run(_,[]) -> [];
run(_,Bad) -> fail({invalid,Bad}).
init(L) when is_list(L) -> loop(1,2,3,L).
loop(_,_,_,[]) -> [];
loop(A,B,C,[X|T]) -> [map(A,B,C,X) | loop(A,B,C,T)].
three(_,_,[]) -> [];
three(A,B,[X|T]) -> [map(A,B,X) | three(A,B,T)].
four(_,_,_,[]) -> [];
four(A,B,C,[X|T]) -> [map(A,B,C,X) | four(A,B,C,T)].
five(_,_,_,_,[]) -> [];
five(A,B,C,D,[X|T]) -> [map(A,B,C,D,X) | five(A,B,C,D,T)].
map(K,X) -> put(last,X),{K,X}.
map(A,B,X) -> {A,B,X}.
map(A,B,C,X) -> {A,B,C,X}.
map(A,B,C,D,X) -> {A,B,C,D,X}.
fail(V) -> error(V).
