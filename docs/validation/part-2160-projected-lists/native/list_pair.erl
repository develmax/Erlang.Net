-module(list_pair).
-export([update/2]).
-record(row,{key=[],counter=[],data=[]}).
update({enter,Name,V},#row{key=K,counter=C,data=D}=S) ->
    Result=lists:reverse(V),
    {N,T}=case C of [] -> {1,[1]}; [H|R] -> {H,[1,H+1|R]} end,
    S#row{key=[{Name,N}|K],counter=T,data=[Result|D]};
update({drop,_},#row{key=[_|Rest]}=S) -> S#row{key=Rest};
update({reset},S) -> S#row{counter=[]};
update(clear,S) -> S#row{data=[]};
update(_,S) -> S.
