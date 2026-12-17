-module(local_rows).
-export([keys/0,run/1,mixed/1,bad/1,tagged/1]).
keys() -> [K || {K,_,_} <- table()].
table() ->
    L=[1,2],
    [{one,fun erlang:abs/1,L},{two,none,L}].
run(Input) -> [V || {_,V} <- rows(Input)].
rows(skip) -> [];
rows(L) -> lists:sort(left(L)) ++ lists:reverse(right(L)).
left(L) -> [{a,X} || X <- L].
right(L) -> [{b,Y} || Y <- L].
mixed(X) -> [A || {A,_} <- uncertain(X)].
uncertain(ok) -> [{a,1}];
uncertain(_) -> [skip,{b,2},{c,3,4}].
bad(X) -> [A || {A,_} <- improper(X)].
improper(X) -> [{one,1}|X].
tagged(L) -> [V || {a,V} <- rows(L)].
