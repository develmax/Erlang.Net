#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Dir]) ->
    {module, memory_case} = code:load_abs(filename:join(Dir,"memory_case")),
    Parent = self(),
    P = spawn(fun() -> memory_case:target(Parent,on_heap) end),
    receive ready -> ok end,
    command(P, collect),
    report(P,0),
    [begin
        command(P,-I),
        report(P,I)
    end || I <- lists:seq(1,300)],
    command(P, replace),
    report(P,301),
    command(P, clear),
    report(P,302),
    command(P, collect),
    report(P,303),
    P ! stop.

command(P, Cmd) ->
    P ! Cmd,
    receive done -> ok after 2000 -> exit(stuck) end.

report(P,I) ->
    [{memory,M},{total_heap_size,T},{garbage_collection_info,G},{garbage_collection,C}] =
        process_info(P,[memory,total_heap_size,garbage_collection_info,garbage_collection]),
    io:format("~B ~B ~B ~B ~B ~B ~B ~B ~B ~B~n",
      [I,T,M-8*T,proplists:get_value(minor_gcs,C)] ++
      [proplists:get_value(K,G) || K <- [heap_block_size,heap_size,old_heap_block_size,old_heap_size,recent_size,stack_size]]).
