-module(mode_scans).
-export([run/1,open/3]).
run(B) when is_binary(B) -> start(B,[raw,shift]).
start(B,Ms) when is_binary(B), is_list(Ms) -> scan(B,Ms,[]).
scan(<<>>,_Ms,Acc) -> lists:reverse(Acc);
scan(B,[M|Ms],Acc) ->
    {Item,R} = read(B,M,[]),
    if Ms =:= [] -> scan(R,[M],[Item|Acc]);
       true -> scan(R,Ms,[Item|Acc])
    end.
read(<<V:8/integer,T/binary>>,Mode,Acc) ->
    if V =:= 0 -> {lists:reverse(Acc),T};
       Mode =:= raw -> read(T,Mode,[V|Acc]);
       Mode =:= shift ->
            W = if V >= 48, V =< 57 -> V - 48; true -> V end,
            read(T,Mode,[W|Acc])
    end;
read(<<>>,_Mode,_Acc) -> throw(incomplete).
open(<<>>,_Ms,Acc) -> lists:reverse(Acc);
open(B,[M|Ms],Acc) ->
    {Item,R} = take(B,M,[]),
    if Ms =:= [] -> open(R,[M],[Item|Acc]);
       true -> open(R,Ms,[Item|Acc])
    end.
take(<<V:8/integer,T/binary>>,Mode,Acc) ->
    if V =:= 0 -> {lists:reverse(Acc),T};
       Mode =:= raw -> take(T,Mode,[V|Acc]);
       Mode =:= shift ->
            W = if V >= 48, V =< 57 -> V - 48; true -> V end,
            take(T,Mode,[W|Acc])
    end;
take(<<>>,_Mode,_Acc) -> throw(incomplete).
