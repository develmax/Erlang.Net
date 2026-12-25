#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Output]) ->
    logger:set_primary_config(level,none),
    Targets = [[M,missing,[1,2]] || M <- [erlang,otp_audit_absent]],
    Cases = [{wake_up,[erlang,exit,[boom]]}] ++
        [{init_p,[parent,[],F]} || F<-[fun otp_audit_absent:missing/0,fun erlang:missing/0]] ++
        [{F,A} || F <- [wake_up,hibernate], A <- Targets] ++
        [{init_p,[parent,[]|A]} || A<-Targets] ++
        [{wake_up,[erlang,error,[undef]]}],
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
