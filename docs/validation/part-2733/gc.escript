#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) -> [run(N) || N <- [0,1,10,100]].
run(N) ->
    Parent=self(),
    {P,R}=spawn_opt(fun() ->
        put(hold,lists:seq(1,N)),
        Parent!ready,
        receive erase -> N=length(erase(hold)), Parent!erased end,
        receive stop->ok end
    end,[monitor,{min_heap_size,4096},{fullsweep_after,2}]),
    receive ready -> ok after 3000 -> error(ready) end,
    Sample=fun(T) ->
        true=erlang:garbage_collect(P,[{type,T}]),
        [{_,G},{_,I},{heap_size,H},{total_heap_size,A}]=process_info(P,
            [garbage_collection,garbage_collection_info,heap_size,total_heap_size]),
        H=proplists:get_value(heap_block_size,I),
        A=H+proplists:get_value(old_heap_block_size,I)+proplists:get_value(mbuf_size,I),
        io:format("~w ~w ~w ~w~n",[N,T,proplists:get_value(minor_gcs,G),[proplists:get_value(K,I) || K <- [old_heap_block_size,old_heap_size,heap_block_size,recent_size,heap_size]]])
    end,
    [Sample(T) || T <- [major,minor,minor,minor,minor]],
    P!erase,
    receive erased -> ok after 3000 -> error(erase) end,
    [Sample(T) || T <- [minor,major]],
    P!stop,
    receive {'DOWN',R,_,P,normal} -> ok after 3000 -> error(timeout) end.
