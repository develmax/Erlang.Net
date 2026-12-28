#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Count]) ->
 N=list_to_integer(Count),
 [code:ensure_loaded(M)||M<-[proc_lib,code,error_handler,code_server]],
 M=otp_audit_absent,
 Tasks=[{empty,fun()->ok end},
 {loaded,fun()->code:ensure_loaded(erlang) end},
 {missing,fun()->code:ensure_loaded(M) end},
 {server,fun()->code_server:call({get_object_code_for_loading,M}) end},
 {mode,fun()->code_server:get_mode() end},
 {error,fun()->erlang:error(undef) end},
 {loaded_bad,fun()->erlang:missing(1,2) end},
 {missing_bad,fun()->otp_audit_absent:missing(1,2) end},
 {missing_fun,fun otp_audit_absent:missing/0}],
 [begin P=self(),spawn(fun()-> [self() ! test || _<-lists:seq(1,N)], {reductions,A}=process_info(self(),reductions),
 try Fun() catch _:_ -> ok end,
 {reductions,B}=process_info(self(),reductions), P!{Name,B-A} end),
 receive X -> io:format("~p~n",[X]) after 1000->error(timeout) end end || _<-lists:seq(1,2),{Name,Fun}<-Tasks].
