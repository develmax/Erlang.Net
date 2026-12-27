#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
-define(M,raw_file_io_delayed).
-define(F,"delayed-control.bin").

main([Output]) ->
    "29" = erlang:system_info(otp_release),
    {error,enoent} = file:read_file_info(?F),
    Rows = [{opening,opening()}, {timers,timers()}, {invalid,invalid()}],
    ok = file:write_file(Output,term_to_binary(Rows,[deterministic]),[exclusive]),
    io:format("~p~n",[Rows]).

wait_down(Ref,Pid) ->
    receive {'DOWN',Ref,process,Pid,Why} -> Why
    after 5000 -> error(missing_down)
    end.

opening() ->
    Token = make_ref(),
    {ok,Pid} = gen_statem:start(?M,{self(),Token,[delayed_write]},[]),
    Ref = monitor(process,Pid),
    {opening,Data} = sys:get_state(Pid),
    #{timer:=none,pid:=Pid,owner:=Owner,secret:=Token,delay_size:=Bytes,
      buffer:=Buffer,delay_time:=Delay,monitor:=Monitor}=Data,
    gen_statem:cast(Pid,postponed),
    {opening,Data} = sys:get_state(Pid),
    Response = gen_statem:call(Pid,{'$open',Token,?F,[binary,read]},infinity),
    {Owner=:=self(),is_reference(Monitor),prim_buffer:size(Buffer),Bytes,Delay,Response,wait_down(Ref,Pid)}.

timers() ->
    {ok,Fd={file_descriptor,?M,#{pid:=Pid,buffer:=Buffer}}} =
        file:open(?F,[raw,binary,write,{delayed_write,64,60000}]),
    Ref = monitor(process,Pid),
    {opened,#{timer:=none,secret:=Token}} = sys:get_state(Pid),
    ok = file:write(Fd,<<"a">>),
    {opened,#{timer:=First}} = sys:get_state(Pid),
    ok = file:write(Fd,<<"bc">>),
    Pid ! {'$timed_out',make_ref()},
    {opened,#{timer:=First}} = sys:get_state(Pid),
    true = is_integer(erlang:cancel_timer(First)),
    acquired = prim_buffer:try_lock(Buffer),
    Pid ! {'$timed_out',Token},
    ok = gen_statem:call(Pid,'$wait',infinity),
    {opened,#{timer:=Second}} = sys:get_state(Pid),
    Pending = {is_reference(Second),First=/=Second,prim_buffer:size(Buffer),file:read_file(?F)},
    ok = prim_buffer:unlock(Buffer),
    true = is_integer(erlang:cancel_timer(Second)),
    Pid ! {'$timed_out',Token},
    {opened,#{timer:=none}} = sys:get_state(Pid),
    Flushed = {prim_buffer:size(Buffer),file:read_file(?F)},
    ok = file:write(Fd,<<"de">>),
    {opened,#{timer:=Third}} = sys:get_state(Pid),
    ok = gen_statem:call(Pid,'$synchronous_flush',infinity),
    ok = gen_statem:call(Pid,'$wait',infinity),
    Sync = {is_reference(Third),erlang:read_timer(Third),prim_buffer:size(Buffer),file:read_file(?F)},
    ok = file:close(Fd),
    Result = {Pending,Flushed,Sync,wait_down(Ref,Pid)},
    ok = file:delete(?F),
    Result.

invalid() ->
    Bad = {file_descriptor,?M,#{}},
    Ops = [{write,[bad,[]]}, {write,[bad,[bad]]}, {write,[bad,"x"]},
           {write,[Bad,"a"]}, {close,[Bad]}, {pwrite,[bad,1,[bad]]},
           {pwrite,[bad,[invalid|tail]]}, {init,[bad]}, {init,[{self(),token,other}]},
           {opened,[unexpected,message,#{}]}, {opened,[info,{'$timed_out',token},#{secret=>token}]}],
    [try apply(?M,F,Args) catch Class:Reason -> {exception,Class,Reason} end || {F,Args} <- Ops].
