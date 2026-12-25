#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Output]) ->
    logger:set_primary_config(level,none),
    Targets = [[erlang,error,[boom]], [erlang,throw,[boom]], [erlang,exit,[boom]],
               [erlang,hd,[[]]], [erlang,node,[]],
               [erlang,raise,[error,custom,[{user_module,entry,1,[]}]]],
               [erlang,raise,[throw,custom,[]]], [otp_audit_absent,missing,[1,2]]],
    Cases = [{init_p,[parent,[],fun otp_audit_absent:missing/0]},
             {init_p,[parent,[],fun erlang:hd/1]},
             {init_p,[parent,[],fun erlang:element/2]},
             {init_p,[parent,[],fun erlang:node/0]}] ++
            [{init_p,[parent,[]|A]} || A <- Targets] ++
            [{F,A} || F <- [wake_up,hibernate], A <- Targets],
    Rows = [capture(F,A) || {F,A} <- Cases],
    ok = file:write_file(Output,term_to_binary(Rows)).
capture(F,A) ->
    {P,R} = spawn_monitor(proc_lib,F,A),
    case F of hibernate -> P ! wake; _ -> ok end,
    receive {'DOWN',R,process,P,Reason} ->
        io:format("~p ~p~n",[F,Reason]),
        [F,A,Reason]
    after 3000 -> error(timeout)
    end.
