#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    [probe({lengths,N},true,1000000) || N <- [1,2,3,4,5,6,9,12]],
    [probe(empty,false,N) || N <- [8369,8370,8371]],
    [probe(Type,S,N) || Type <- [atomics,counters,striped,bm,ac,regex],
        {S,N} <- [{false,10000},{true,10000},{true,1000000}]].

probe(Type,Shared,Limit) ->
    {Pid,Ref} = spawn_opt(fun() ->
        X = case Type of
            {lengths,N} -> binary:compile_pattern([<<1>>,binary:copy(<<2>>,N)]);
            empty -> ok;
            atomics -> atomics:new(131072,[]);
            counters -> counters:new(131072,[atomics]);
            striped -> counters:new(131072,[write_concurrency]);
            bm -> binary:compile_pattern(<<"abc">>);
            ac -> binary:compile_pattern([<<"abc">>,<<"def">>]);
            regex -> re:compile(<<"abc">>)
        end,
        Before = usage(),
        put(hold,X),
        garbage_collect(),
        After = usage(),
        Info = case Type of atomics -> atomics:info(X); counters -> counters:info(X); striped -> counters:info(X); _ -> #{} end,
        exit({alive,maps:get(memory,Info,undefined),Before,After,process_info(self(),binary)})
    end,[monitor,{min_heap_size,4096},{max_heap_size,#{size=>Limit,
        include_shared_binaries=>Shared,error_logger=>false}}]),
    receive
        {'DOWN',Ref,process,Pid,Reason} ->
            io:format("~p ~p ~p ~p~n",[Type,Shared,Limit,Reason])
    after 5000 -> error(timeout)
    end.

usage() ->
    {garbage_collection_info,Info} = process_info(self(),garbage_collection_info),
    proplists:get_value(bin_vheap_size,Info) + proplists:get_value(bin_old_vheap_size,Info).
