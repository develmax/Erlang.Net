#!/usr/bin/env escript
-mode(compile).
main([Dir,Output]) ->
    {module,reduction_protocol}=code:load_abs(filename:join(Dir,"reduction_protocol")),
    Samples=lists:map(fun(_)->row() end,lists:seq(1,32)),
    ok=file:write_file(Output,term_to_binary(Samples)),
    io:format("~p~n",[hd(Samples)]),
    io:format("samples=~p unpublished=~p~n",[length(Samples),
        length([X||{_,_,{_,0},{_,0},_,_}=X<-Samples])]).
row() ->
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->Parent!{self(),reduction_protocol:run()} end),
    receive
        {Pid,Row}->receive {'DOWN',Ref,process,Pid,normal}->Row after 5000->error(no_exit) end;
        {'DOWN',Ref,process,Pid,Why}->error(Why)
    after 5000-> error(timeout)
    end.
