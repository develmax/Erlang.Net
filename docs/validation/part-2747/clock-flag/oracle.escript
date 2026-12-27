#!/usr/bin/env escript
-mode(compile).
main([Dir,Output]) ->
    {module,clock_protocol} = code:load_abs(filename:join(Dir,"clock_protocol")),
    Parent = self(),
    {Pid,Ref} = spawn_monitor(fun() -> Parent ! {self(),clock_protocol:run()} end),
    Result = receive
        {Pid,X} ->
            receive {'DOWN',Ref,process,Pid,Reason} -> normal = Reason, X after 5000 -> error(termination) end;
        {'DOWN',Ref,process,Pid,Why} -> error({failed,Why})
    after 30000 -> error(timeout)
    end,
    {{Mode,Stage},Wrong,_,Stage,{Mode,Final},Final,Signals,_} = Result,
    ok = file:write_file(Output,term_to_binary(Result)),
    io:format("ok oracle mode=~p first=~p next=~p invalid=~p signals=~p~n",
              [Mode,Stage,Final,length(Wrong),length(Signals)]).
