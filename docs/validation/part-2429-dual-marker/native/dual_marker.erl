-module(dual_marker).
-export([run/2]).
run(Pid,Question) ->
    Ticket=make_ref(),
    Ref=erlang:monitor(process,Pid),
    Pid ! {Question,Ticket,self()},
    receive
        {'DOWN',Ref,process,_,_Why} -> unavailable;
        {Ticket,Result} ->
            erlang:demonitor(Ref,[flush]),
            Result
    end.
