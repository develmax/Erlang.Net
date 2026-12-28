#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    Parent=self(),
    Filter=fun(#{msg:={report,#{label:={proc_lib,crash},report:=[Own,_]}}},_) ->
        Parent ! {report,Own}, stop; (_,_) -> ignore end,
    ok=logger:add_primary_filter(audit,{Filter,none}),
    {P,R}=spawn_monitor(proc_lib,init_p,[Parent,[],proc_lib,wake_up,[erlang,exit,[boom]]]),
    receive {'DOWN',R,process,P,boom}->ok after 3000->error(exit) end,
    Reports = drain(),
    2=length(Reports),
    [begin
        P=proplists:get_value(pid,Own),
        [Parent]=proplists:get_value(ancestors,Own),
        {exit,boom,Stack}=proplists:get_value(error_info,Own),
        io:format("~w ~w ~w ~w~n",[proplists:get_value(initial_call,Own),Stack,proplists:get_value(stack_size,Own),proplists:get_value(reductions,Own)])
    end || {report,Own}<-Reports].
drain() -> receive X->[X|drain()] after 0->[] end.
