#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    [run(K,W,L) || K <- [0,1,2,65535], W <- [0,1,2,3], L <- [4500,6500,8370,10000]].

run(K,W,L) ->
    {P,R}=spawn_opt(fun() ->
        put(hold,lists:seq(1,100)),
        warmup(W),
        process_flag(max_heap_size,#{size=>L,error_logger=>false}),
        collect(),
        {_,G}=process_info(self(),garbage_collection),
        exit({alive,proplists:get_value(minor_gcs,G)})
    end,[monitor,{min_heap_size,4096},{fullsweep_after,K}]),
    receive
        {'DOWN',R,process,P,Reason} -> io:format("~p ~p ~p ~p~n",[K,W,L,Reason])
    after 5000 -> error(timeout)
    end.

warmup(0) -> ok;
warmup(N) -> collect(),warmup(N-1).
collect() -> true=erlang:garbage_collect(self(),[{type,minor}]).
