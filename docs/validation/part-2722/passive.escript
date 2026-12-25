#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    Parent=self(),
    Filter=fun(#{msg:={report,#{label:={proc_lib,crash},report:=[_Own,_]}}},_) ->
        stop; (_,_) -> ignore end,
    ok=logger:add_primary_filter(audit,{Filter,none}),
    erlang:trace_pattern({logger,macro_log,4},true,[local]),
    erlang:trace(new_processes,true,[garbage_collection,call]),
    [begin
    {P,R}=spawn_opt(proc_lib,init_p,[Parent,[],proc_lib,wake_up,[erlang,exit,[boom]]],[monitor,{min_heap_size,N}]),
    receive {'DOWN',R,process,P,boom}->ok after 3000->error(exit) end,
    D=erlang:trace_delivered(P),receive {trace_delivered,P,D}->ok end, Reports = drain(),
    io:format("~w~n",[[{G, [proplists:get_value(K,Info)||K<-[heap_size,heap_block_size,old_heap_size,stack_size,need,wordsize]]}||{trace,Pid,G,Info}<-Reports,Pid=:=P,G=/=call]]),

    io:format("~p ~p~n",[N,[{proplists:get_value(reductions,Own),proplists:get_value(heap_size,Own)}||{trace,_,call,{logger,macro_log,[_,_,#{report:=[Own,_]},_]}}<-Reports]])
    end||N<-[233,233,376,610,987]].
drain() -> receive X->[X|drain()] after 0->[] end.
