-module(remote_columns).
-export([run/2,replace/2,cols/2,project/3,key/1,open/2,get/1,get/2,put/1,put/2]).
run({row,_,_}=R,D) ->
  T=D:key(foo),
  Z=lists:zip(D:get(T,names),tl(tuple_to_list(R))),
  D:put(T,[{K,project(K,V,D)} || {K,V} <- Z]).
replace(R,D) ->
  T=D:key(bar),
  [_|L]=D:get(R),
  D:put([T|L]).
cols(R,D) ->
  [A,B,C,E,F]=D:get([one,two,three,four,five],R),
  {row,inc(A),B,inc(C),inc(E),F}.
project(a=K,L,D) ->
  T=D:key(K),
  R=D:open(T,[]),
  N=D:get(key,R),
  [inc_pair(X,N) || X <- L];
project(_,V,_) -> V.
inc(X) -> X+1.
inc_pair(X,N) -> X+N.
key(V) -> {k,V}.
open({k,a},[]) -> 10.
get(L) -> L.
get({k,foo},names) -> [a,b];
get(key,N) -> N;
get(_,R) -> R.
put(L) -> L.
put(K,L) -> {K,L}.
