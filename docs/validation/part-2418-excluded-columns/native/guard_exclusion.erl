-module(guard_exclusion).
-export([run/5]).
-record(r,{id,name}).
run(Time,Info=#r{},Data,Key,Rows) -> route(Time,Info,Data,Key,Rows).
route(Time,#r{name=N}=Info,Data,Key,Rows) ->
    Mode = verbose,
    case get(Info,Key,Rows) of
        {Type,_,_} when Type==skip; Type==empty -> ok;
        {Type,Dest,Fd} ->
            Str = if Type == skip, Dest == brief -> "ignored"; true -> "~p ~p ~p" end,
            pack(Fd,Str,[head(N,Type,Mode,Time,extra),title(Type,Mode,Info),term(Type,Data)])
    end.
get(_,K,R) -> case lists:member(K,R) of true -> {K,brief,field}; false -> {empty,none,other} end.
head(A,B,C,D,E) -> {A,B,C,D,E}.
title(A,B,C) -> {A,B,C}.
term(A,B) -> {A,B}.
pack(Fd,Format,Args) -> {Fd,Format,Args}.
