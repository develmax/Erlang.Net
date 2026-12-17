-module(bound_calls).
-export([collect/1,route/2,another/2,join/2,start/1,new/1]).
-record(bucket,{index=#{},seen=sets:new(),label}).
collect(Xs)->gather(Xs).
gather(Xs)->lists:foldl(fun add/2,[],Xs).
add(X,A)->[X|A].
route(A,B)->step(A,B).
another(A,B)->step(A,B).
step(A,B)->walk(B,[],A,3).
walk([H|T],L,A,N) when N>0->walk(T,[H|L],A,N-1);
walk(_,L,A,_)->{A,L}.
join(A,B)->combine(A,B).
combine(A,B)->sets:union(A,B).
start(X)->bucket({seed,X}).
new(X)->bucket(X).
bucket(Tag)->#bucket{label=Tag}.
