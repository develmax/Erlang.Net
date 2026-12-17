-module(sorted_fields).
-export([pairs/1,names/1,reuse/1,unknown/1,mixed/1,tags/0]).
pairs(L) ->
    Pairs=[{B,A} || {A,B} <- L],
    [X || {_,X} <- lists:sort(Pairs)].
names(M) -> [K || {K,_} <- maps:to_list(M)].
reuse(L) ->
    R=[{Y,X} || {X,Y} <- L],
    S=lists:sort(R),
    [X || {_,X} <- S].
unknown(L) -> [X || {_,X} <- lists:sort(L)].
mixed(L) ->
    S=[case Z of skip -> no; X -> {key,X} end || Z <- L],
    [X || {_,X} <- lists:sort(S)].
tags() -> [X || {X,_,_} <- rows()].
rows() -> [{a,1,2},{b,3,4}].