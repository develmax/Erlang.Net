#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    Parent=self(),
    Filter=fun(#{msg:={report,#{label:={proc_lib,crash},report:=[_,Ns]}}},_) ->
        Parent ! {report,Ns},stop; (_,_) ->ignore end,
    ok=logger:add_primary_filter(audit,{Filter,none}),
    [run(N,Trap,Cycle) || {N,Trap,Cycle}<-[{3,0,false},{18,0,false},{4,2,false},{3,0,true}]].
run(N,Trap,Cycle)->
    {Root,Ref}=spawn_monitor(fun()-> receive go -> proc_lib:wake_up(erlang,exit,[boom]) end end),
    Ps=chain(1,N,Trap,Root,[]),
    case Cycle of
        true -> lists:last(Ps)!{link,hd(Ps),self()},receive linked->ok after 2000->error(link) end;
        false -> ok
    end,
    Root!go,
    receive {report,Ns} ->
        Labels=[proplists:get_value(process_label,Info)||{neighbour,Info}<-Ns],
        io:format("~p ~p ~p ~w~n",[N,Trap,Cycle,Labels]),
        [begin
            [pid,registered_name,process_label,initial_call,current_function,ancestors,message_queue_len,
             links,trap_exit,status,heap_size,stack_size,reductions,current_stacktrace]=[K || {K,_}<-Info],
            {sample,worker,['Argument__1']}=proplists:get_value(initial_call,Info),
            1=proplists:get_value(message_queue_len,Info)
        end||{neighbour,Info}<-Ns]
    after 3000->error(report) end,
    receive {'DOWN',Ref,process,Root,boom}->ok after 3000->error(exit) end,
    [exit(P,kill)||P<-Ps].
chain(I,N,_,_,Acc) when I>N -> lists:reverse(Acc);
chain(I,N,T,Prev,Acc) ->
    Parent=self(),
    P=spawn(fun()->
        process_flag(trap_exit,I=:=T),
        put('$process_label',I),put('$ancestors',[Prev]),put('$initial_call',{sample,worker,1}),
        link(Prev),self()!private,Parent!ready,wait()
    end),
    receive ready -> chain(I+1,N,T,P,[P|Acc]) after 2000->error(timeout) end.
wait()->receive {link,P,From}->link(P),From!linked,wait() end.
