#!/usr/bin/env escript
-mode(compile).
-export([wake/1]).
main(_) ->
    register(heap_observer,self()),
    [check(M,K,N) || M <- [erlang,proc_lib], K <- [1,120,180,183], N <- [233,610]].

wake({tag,L}) ->
    L=lists:seq(1,length(L)),
    receive go -> heap_observer ! {awake,self()} end,
    receive stop -> ok end.

check(M,K,N) ->
    {P,R} = spawn_opt(fun() -> M:hibernate(?MODULE,wake,[{tag,lists:seq(1,K)}]) end,[monitor,{min_heap_size,N}]),
    wait(P,2000),
    Keys = [heap_size,total_heap_size,stack_size],
    Sleep = process_info(P,Keys),
    P ! go,
    receive {awake,P} -> ok after 3000 -> error(wake) end,
    wait(P,2000),
    io:format("~w ~w ~w ~w ~w~n",[M,K,N,Sleep,process_info(P,heap_size)]),
    P ! stop,
    receive {'DOWN',R,process,P,normal} -> ok after 3000 -> error(exit) end.

wait(_,0) -> error(timeout);
wait(P,N) ->
    case process_info(P,status) of
        {status,waiting} -> ok;
        _ -> timer:sleep(1), wait(P,N-1)
    end.
