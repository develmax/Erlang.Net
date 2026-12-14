-module(short_results_probe).
-export([swap/2,measure/1,convert/1,cells/2,filter/1,carry/2,preserve/3]).
swap({_,_}=K,T) -> ets:insert(T,K),T.
measure(L) when is_list(L) -> length(L);
measure(I) when is_integer(I) -> I.
convert(X) -> pack(3,integer_to_list(X div 1000)).
pack(N,L) -> {N,L}.
cells(A,B) -> fun(V) -> [A,V,B] end.
filter(Xs) -> F=fun(skip)->false;(_)->true end, lists:filter(F,Xs).
carry(Xs,K) -> F=fun(X)-> X=/=K end, lists:filter(F,Xs).
preserve(A,B,C) -> [B,A,C,C].
