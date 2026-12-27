#!/usr/bin/env escript
-mode(compile).
main([Dir,Output]) ->
    {module,schedstats_protocol} = code:load_abs(filename:join(Dir,"schedstats_protocol")),
    Parent = self(),
    {Pid,Ref} = spawn_monitor(fun() -> Parent ! {self(),schedstats_protocol:run()} end),
    Result = receive
        {Pid,X} ->
            receive {'DOWN',Ref,process,Pid,Reason} -> normal = Reason, X after 5000 -> error(termination) end;
        {'DOWN',Ref,process,Pid,Why} -> error({failed,Why})
    after 30000 -> error(timeout)
    end,
    {N,_,Errors,First,{Total,Window},Last} = Result,
    ok = file:write_file(Output,term_to_binary(Result)),
    io:format(standard_error,"~tp~n",[{First,Total,Window,Last}]),
    io:format("ok oracle lanes=~p invalid=~p~n",[N,length(Errors)]).
