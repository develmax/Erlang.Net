-module(key_pairs).
-export([emit/2, numeric/2]).
emit(L,T) ->
    {first,A}=lists:keyfind(first,1,L),
    {second,B}=lists:keyfind(second,1,L),
    {fmt,[T,A,B]}.
numeric(L,T) ->
    {1,A}=lists:keyfind(1,1,L),
    {second,B}=lists:keyfind(second,1,L),
    {fmt,[T,A,B]}.
