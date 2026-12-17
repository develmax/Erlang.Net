-module(record_map_probe).
-export([start/3,open/3,other/3,select/3]).
-record(row,{id,entries}).
start(K,V,S) -> push(K,V,ensure(S)).
ensure(#row{}=S) -> S.
push(K,V,#row{entries=D}=S) -> S#row{entries=maps:put(K,[V|maps:get(K,D,[])],D)}.
open(K,V,#row{entries=D}=S) -> S#row{entries=maps:put(K,[V|maps:get(K,D,[])],D)}.
other(K,V,#row{entries=D}=S) -> S#row{entries=maps:put(K,[V|maps:get(V,D,[])],D)}.
select(_,Acc,"go") -> {value,lists:foldl(fun keep/2,Acc,lists:seq(1,3))};
select(_A,Acc,_B) -> {value,Acc}.
keep(X,A) -> [X|A].
