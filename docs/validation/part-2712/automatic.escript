#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) -> [run(N) || N <- [0,20000,23210,23211,23212,30000,40000,46421,46422,46423,50000,75000,131072,524288]].
run(N) ->
    {P,R}=spawn_opt(fun() ->
        put(hold,lists:seq(1,100)),
        true=erlang:garbage_collect(),
        [begin
            case I of
                1 -> put(first,binary:copy(<<1>>,8*N));
                3 -> put(second,binary:copy(<<2>>,8*N));
                _ -> ok
            end,
            {_,Before}=process_info(self(),garbage_collection),
            true=erlang:garbage_collect(self(),[{type,minor}]),
            {_,G}=process_info(self(),garbage_collection),
            {_,B}=process_info(self(),garbage_collection_info),
            io:format("~p ~p ~p ~p ~p~n",[N,I,proplists:get_value(minor_gcs,Before),proplists:get_value(minor_gcs,G),[proplists:get_value(Key,B) || Key <- [bin_vheap_size,bin_vheap_block_size,bin_old_vheap_size,bin_old_vheap_block_size]]])
        end || I <- lists:seq(1,6)]
    end,[monitor,{min_heap_size,4096}]),
    receive {'DOWN',R,_,P,normal} -> ok after 3000 -> error(timeout) end.
