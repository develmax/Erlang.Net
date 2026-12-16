-module(filtered_rows).
-export([run/1,read/1,keep/1,guarded/1]).
-record(row,{key,value}).
run(L) -> [R || R <- L,is_record(R,row)].
read(L) -> [copy(K,V) || {K,V} <- L].
keep(L) -> [{R,L} || R=#row{} <- L].
guarded(L) -> [V || #row{value=V} <- L,is_integer(V)].
copy(K,V) -> {V,K}.
