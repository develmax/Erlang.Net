#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Output]) ->
    logger:set_primary_config(level,none),
    Targets = [[M,F,A] || {M,F} <- [{erlang,exit},{erlang,missing},{otp_audit_absent,missing}], A <- [[boom]]],
    Cases = [{F,A} || _ <- lists:seq(1,4), F <- [wake_up,hibernate], A <- Targets],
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
