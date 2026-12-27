#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
-define(M,raw_file_io_compressed).
-define(D,raw_file_io_deflate).
-define(I,raw_file_io_inflate).
-define(F,"compressed-\x{3A9}-\x{4E2D}.gz").

main([Target]) ->
    {error,enoent} = file:read_link_info(?F),
    Bad = {file_descriptor,?M,other},
    Ops = [{?M,write,[bad,[]]}, {?M,write,[bad,[bad]]}, {?M,write,[bad,"x"]},
           {?M,write,[Bad,"a"]}, {?M,close,[Bad]}, {?M,pwrite,[bad,1,[bad]]},
           {?M,pwrite,[bad,[invalid|tail]]}, {?M,open_layer,["unused",[],[compressed]]},
           {?M,open_layer,["unused",[append],[compressed]]},
           {?M,open_layer,["unused",[write,read],[compressed]]},
           {?D,callback_mode,[]}, {?I,callback_mode,[]},
           {?D,init,[bad]}, {?I,init,[bad]}, {?D,init,[{bad,token,[compressed_one]}]},
           {?D,opening,[{call,from},{'$open',other,"unused",[]},#{secret=>token}]},
           {?I,opening,[{call,from},{'$open',token,"unused",[]},#{secret=>token}]},
           {?D,opened,[cast,ignored,#{}]}, {?I,opened_active,[cast,ignored,#{}]},
           {?I,opened_passthrough,[info,ignored,#{}]},
           {?D,opened,[{call,{other,tag}},[close],#{owner=>expected}]},
           {?I,opened_active,[{call,{other,tag}},[read,1],#{owner=>expected}]},
           {?I,opened_passthrough,[{call,{other,tag}},[read,1],#{owner=>expected}]},
           {?D,terminate,[normal,opened,#{}]}, {?I,terminate,[normal,opened_active,#{}]}],
    Direct = [{Op,direct(Op)} || Op <- Ops],
    Rows = [{writer,opening(?D,compressed)},{reader,opening(?I,compressed)},
            {one,opening(?I,compressed_one)},{active,opened(active)},
            {passthrough,opened(passthrough)},{invalid,Direct}],
    {error,enoent} = file:read_link_info(?F),
    ok = file:write_file(Target,term_to_binary(Rows,[deterministic]),[exclusive]),
    io:format("~p controls ~p direct calls~n",[length(Rows),length(Direct)]).

direct({M,F,A}) ->
    try apply(M,F,A) catch C:R -> {exception,C,R} end.

opening(Module,Mode) ->
    Token=make_ref(),
    {ok,Pid} = gen_statem:start(Module,{self(),Token,[Mode]},[]),
    Ref = monitor(process,Pid),
    {opening,Data=#{secret:=Token}} = sys:get_state(Pid),
    Before = shape(Data),
    gen_statem:cast(Pid,postponed),
    {opening,Data} = sys:get_state(Pid),
    Response = gen_statem:call(Pid,{'$open',Token,?F,[binary,read]},infinity),
    {Before,Response,wait_down(Ref,Pid)}.

opened(Mode) ->
    Bytes = case Mode of active -> zlib:gzip(<<"abc">>); _ -> <<"abc">> end,
    ok = file:write_file(?F,Bytes,[exclusive]),
    {ok,Fd={file_descriptor,?M,{_,Pid}}} = file:open(?F,[raw,binary,read,compressed]),
    Ref = monitor(process,Pid),
    {ok,<<"a">>} = file:read(Fd,1),
    {State,Data} = sys:get_state(Pid),
    true = erlang:garbage_collect(Pid),
    Shape = shape(Data),
    ok = file:close(Fd),
    Reason = wait_down(Ref,Pid),
    ok = file:delete(?F),
    {State,Shape,Reason}.

shape(Data=#{owner:=Owner,monitor:=Monitor,position:=Position}) ->
    Keys = case maps:is_key(flush,Data) of
        true -> [deflate,flush];
        false -> [choose_state,inflate,reset]
    end,
    Used = case Data of #{buffer:=B} -> prim_buffer:size(B); _ -> none end,
    Funs = [info(K,maps:get(K,Data)) || K <- Keys],
    {Owner=:=self(),is_reference(Monitor),Position,lists:sort(maps:keys(Data)),Used,Funs}.

info(Key,Fun) ->
    {env,Env} = erlang:fun_info(Fun,env),
    {index,Index} = erlang:fun_info(Fun,index),
    Call = case Key of
        choose_state -> local;
        _ ->
            Args = case Key of deflate -> [<<>>]; inflate -> [<<>>]; _ -> [] end,
            try apply(Fun,Args) catch C:R -> {exception,C,R} end
    end,
    {Key,erlang:fun_info_mfa(Fun),Index,[is_reference(Ref) || Ref <- Env],Call}.

wait_down(Ref,Pid) ->
    receive {'DOWN',Ref,process,Pid,Why} -> Why
    after 5000 -> error(missing_down)
    end.
