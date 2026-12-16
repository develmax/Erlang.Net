-module(list_pair).
-export([update/2]).
-record(row,{key,counter,data}).
update(V,#row{counter=C}=S) ->
    Result=lists:reverse(V),
    {N,T}=case C of [] -> {1,[1]}; [H|R] -> {H,[1,H+1|R]} end,
    S#row{key=N,counter=T,data=Result}.
