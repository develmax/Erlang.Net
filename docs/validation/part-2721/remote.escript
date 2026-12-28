#!/usr/bin/env escript
-mode(compile).
main([Name,Visibility]) ->
    Node=list_to_atom(Name),
    true=net_kernel:connect_node(Node),
    Visibility=atom_to_list(lists:member(Node,nodes())),
    Parent=self(),
    Filter=fun(#{msg:={report,#{label:={proc_lib,crash},report:=[_,Ns]}}},_) ->
        Parent ! {report,Ns},stop; (_,_) ->ignore end,
    ok=logger:add_primary_filter(audit,{Filter,none}),
    Worker=spawn(Node,timer,sleep,[infinity]),
    Monitor=monitor(process,Worker),
    {Root,Ref}=spawn_monitor(fun()->
        link(Worker),
        proc_lib:wake_up(erlang,exit,[boom])
    end),
    receive {report,Ns} ->
        [begin
             Worker=proplists:get_value(pid,Info),
             false=proplists:get_value(trap_exit,Info)
         end || {neighbour,Info}<-Ns],
        io:format("remote ~s ~p~n",[Visibility,length(Ns)])
    after 5000 -> error(missing_report) end,
    receive {'DOWN',Ref,process,Root,boom}->ok after 5000->error(root) end,
    receive {'DOWN',Monitor,process,Worker,boom}->ok after 5000->error(worker) end.
