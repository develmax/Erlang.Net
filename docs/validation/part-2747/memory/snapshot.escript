#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Dir]) ->
    {module,snapshot_case} = code:load_abs(filename:join(Dir,"snapshot_case")),
    [probe(N,Op) || N <- [1,20,25,30,36,45,51,63,81,90,128,199,256,512,1000],
                   Op <- [get,erase]],
    ok.

probe(N, Op) ->
    Parent = self(),
    P = snapshot_case:start(Parent),
    receive ready -> ok after 3000 -> exit(no_start) end,
    report(P,N,Op,-1),
    [begin
        P ! Cmd,
        receive done -> ok after 5000 -> exit({stuck,N,Op,Cmd}) end,
        report(P,N,Op,Step)
    end || {Cmd,Step} <- [{N,0},{Op,1},{minor,2},{minor,3},{major,4}]],
    P ! inspect,
    receive Entries when is_list(Entries) ->
        true = lists:sort(Entries) =:= [{I,I} || I <- lists:seq(1,N)]
    after 3000 -> exit(no_snapshot)
    end,
    receive done -> ok after 3000 -> exit(no_ack) end,
    P ! stop.

report(P,N,Op,Step) ->
    [{memory,M},{total_heap_size,T},{garbage_collection_info,G},{garbage_collection,C}] =
        process_info(P,[memory,total_heap_size,garbage_collection_info,garbage_collection]),
    io:format("~B ~p ~B ~B ~B ~B ~B ~B ~B ~B ~B ~B~n",
      [N,Op,Step,T,M-8*T,proplists:get_value(minor_gcs,C)] ++
      [proplists:get_value(K,G) || K <- [heap_block_size,heap_size,old_heap_block_size,old_heap_size,recent_size,stack_size]]).
