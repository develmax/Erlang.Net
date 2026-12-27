#!/usr/bin/env escript
-mode(compile).
main([Dir,Output]) ->
    {module,dirty_context}=code:load_abs(filename:join(Dir,"dirty_context")),
    Rows=[row()||_<-lists:seq(1,64)],
    ok=file:write_file(Output,term_to_binary(Rows)),
    io:format("samples=~p first=~w deltas=~w~n",[length(Rows),hd(Rows),
        lists:usort([{B-A,C-B,D-C,E-D,F-E}||{A,B,C,D,E,F}<-Rows])]).

row() ->
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->Parent!{self(),dirty_context:run()} end),
    receive
        {Pid,Row}->receive {'DOWN',Ref,process,Pid,normal}->Row after 5000->error(no_exit) end;
        {'DOWN',Ref,process,Pid,Why}->error(Why)
    after 5000->error(timeout)
    end.
