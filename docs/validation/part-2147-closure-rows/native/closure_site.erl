-module(closure_site).
-export([delayed/1, loose/1, bad/1, merge/2, walk/2, report/3, lower/2]).
delayed(B) -> fun(N) -> Rows=collect(N,B,[]), [take(K) || {K,_} <- Rows] end.
collect(0,_,A) -> lists:reverse(A);
collect(N,B,A) -> collect(N-1,B,[pair(B,N)|A]).
pair(B,N) -> {N,B}.
take(N) -> N+1.
loose(B) -> fun(N) -> Rows=untyped(N,B,[]), [take(K) || {K,_} <- Rows] end.
untyped(0,_,A) -> lists:reverse(A);
untyped(N,B,A) -> untyped(N-1,B,[B|A]).
bad(B) -> fun(_) -> [take(K) || {K,_} <- B] end.
merge({P,K},[]) -> [{P,K}];
merge({P,K},[{Q,V}|T]) when P < Q -> [{P,K},{Q,V}|T];
merge(E,[H|T]) -> [H|merge(E,T)].
walk(_,[]) -> done;
walk(C,[{K,V}|T]) -> notify(C,K,V), walk(C,T).
notify(C,K,V) -> put(C,{K,V}).
report(A,B,L) -> [{K,combine(V,A,B)} || {K,V} <- L].
combine(V,A,B) -> {V,A,B}.
lower(one,A) -> C=10, pair(C,A);
lower(two,A) -> C=20, pair(C,A).

