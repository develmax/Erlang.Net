#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    Prev=erlang:system_flag(system_logger,self()),
    try [run(K,L,Type) || K <- [0,1,2,65535], L <- [4185,4500,6500,8370], Type <- [major,minor]]
    after erlang:system_flag(system_logger,Prev) end.

run(K,L,Type) ->
    {P,R}=spawn_opt(fun() ->
        put(hold,lists:seq(1,100)),
        collect(4,Type)
    end,[monitor,{fullsweep_after,K},{min_heap_size,4096},{max_heap_size,#{size=>L,kill=>false}}]),
    io:format("~p ~p ~p ~w~n",[K,L,Type,read(P,R,[])]).

collect(0,_) -> ok;
collect(N,Type) ->
    true=erlang:garbage_collect(self(),[{type,Type}]),
    collect(N-1,Type).

read(P,R,Acc) ->
    receive
        {log,error,_,[P,_,N,false,true,_,I,_],_} when length(I) == 11 -> read(P,R,[N|Acc]);
        {'DOWN',R,_,P,normal} -> drain(P,Acc)
    after 3000 -> error(timeout)
    end.

drain(P,Acc) ->
    receive
        {log,error,_,[P,_,N,false,true,_,I,_],_} when length(I) == 11 -> drain(P,[N|Acc])
    after 100 -> lists:reverse(Acc)
    end.
