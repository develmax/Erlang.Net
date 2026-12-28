#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
 logger:set_primary_config(level,none),
 [code:ensure_loaded(M)||M<-[proc_lib,code,error_handler,code_server]],
 erlang:trace_pattern({'_','_','_'},true,[local]),
 lists:foreach(fun({F,M})-> run(F,M) end,[{wake_up,otp_audit_absent},{hibernate,otp_audit_absent},{wake_up,erlang}]).
run(F,M)->
 P=spawn(fun()->receive go -> apply(proc_lib,F,[M,missing,[1,2]]) end end),
 R=monitor(process,P), erlang:trace(P,true,[call,arity,send,'receive',running]),
 P!go, case F of hibernate -> P!wake;_->ok end,
 receive {'DOWN',R,_,_,_}->ok end,
 D=erlang:trace_delivered(P), receive {trace_delivered,P,D}->ok end,
 io:format("~p ~p~n",[F,M]), drain(P).
drain(P)-> receive {trace,P,call,X}->io:format("~p~n",[X]),drain(P);{trace,P,K,_,_}->io:format("~p~n",[K]),drain(P);{trace,P,K,_}->io:format("~p~n",[K]),drain(P) after 0 ->ok end.
