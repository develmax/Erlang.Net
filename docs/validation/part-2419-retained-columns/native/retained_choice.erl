-module(retained_choice).
-export([run/6]).
-record(entry,{name,action}).
-record(config,{items,style}).
run(R=#entry{},K,C=#config{},A,B,D) -> handle(R,K,C,A,B,D).
handle(R,K,#config{style=S}=C,A,B,D) ->
    case query(R,K,C) of
        {ignore,_,_} -> ok;
        {Type,Dest,Fd} ->
            case convert(A,Type,B) of
                [] when R#entry.action==left; R#entry.action==right -> ok;
                Text ->
                    Str = if Type==key, Dest==primary -> "first"; true -> "second" end,
                    pack(Fd,Str,[header(A,Type,S,D),title(Type,S,R),Text])
            end
    end.
query(_,K,C) -> case C#config.items of [] -> {ignore,primary,none}; [F] -> {K,primary,F}; [F|_] -> {K,other,F} end.
convert(_,_,B) -> B.
header(A,T,S,D) -> {A,T,S,D}.
title(T,S,R) -> {T,S,R}.
pack(Fd,Str,List) -> {Fd,Str,List}.
