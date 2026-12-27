#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
-define(M,raw_file_io_delayed).
-define(F,"delayed.bin").

main([Output]) ->
    "29" = erlang:system_info(otp_release),
    {win32,nt} = os:type(),
    {error,enoent} = file:read_file_info(?F),
    Exports = lists:sort(?M:module_info(exports) -- [{module_info,0},{module_info,1}]),
    Rows = [{K,[{Op,observe(Op)} || Op <- Ops]} || {K,Ops} <- cases()],
    ok = file:write_file(Output,term_to_binary({Exports,Rows},[deterministic]),[exclusive]),
    io:format("~p signatures, ~p groups, ~p operations, ~p exceptions~n",
        [length(Exports),length(Rows),lists:sum([length(R) || {_,R} <- Rows]),
            length([ok || {_,R} <- Rows,{_,{exception,_,_}} <- R])]).

cases() ->
    Delay = {delayed_write,6,60000},
    Open = {open,[raw,binary,write,read,Delay]},
    Common = [{write,[[]]},visible, {write,[[97,<<"bc">>]]},visible,
        {write,[<<"de">>]},visible,{write,[<<"f">>]},visible,{write,[<<"123456">>]},visible,
        {write,[<<"z">>]},visible,{position,[cur]},visible,
        {write,[[13,10]]}, {sync,[]}, visible, {position,[bof]},{read_line,[]},
        {pread,[0,3]}, {pread,[[{0,2},{2,1},{99,1}]]},
        {pwrite,[1,<<"a">>]}, {pwrite,[[{0,"0"},{5,[49,<<"2">>]}]]}, visible,
        {write,[[bad]]},{pwrite,[1,[bad]]},{pwrite,[[{1,[bad]}]]},
        {position,[3]},{truncate,[]},{datasync,[]}, visible,
        {read_info,[]}, {position,[eof]},{write,["end"]},visible,{close,[]},visible],
    Quick = [{write,["12"]},visible,{sync,[]},visible,{write,["34"]},visible,{close,[]},visible],
    [
        {failure,[{open,[raw,binary,read,Delay]},visible,
             {open,[binary,read,Delay]},visible]},
        {raw,[Open|Common] ++ [{close,[]},{read,[1]},{position,[cur]},delete]},
        {server,[{open,[binary,write,read,Delay]}|Common] ++ [{close,[]},{read,[1]},delete]},
        {raw_list,[{open,[raw,read,write,Delay]}|Quick] ++ [delete]},
        {server_list,[{open,[read,write,Delay]}|Quick] ++ [delete]},
        {default,[{open,[raw,binary,write,delayed_write]}|Quick] ++ [delete]},
        {duplicate,[{open,[raw,binary,write,{delayed_write,1,60000},Delay]}|Quick] ++ [delete]},
        {timer,[{open,[raw,binary,write,{delayed_write,128,30}]},{write,[<<"timer">>]},
             {await,<<"timer">>},{write,[<<"2">>]},{await,<<"timer2">>},{close,[]},visible,delete]},
        {immediate,[{open,[raw,binary,write,{delayed_write,0,60000}]}|Quick] ++ [delete]},
        {negative,[{open,[raw,binary,write,{delayed_write,-1,60000}]}|Quick] ++ [delete]},
        {flush_on_read,[Open,{write,[<<"abc">>]},visible,{pread,[0,3]},visible,
             {write,[<<"d">>]},visible,{read,[1]},visible,{write,["ef"]},visible,
             {read_info,[]},visible,{close,[]},delete]},
        {operations,[Open,{write,[<<"abcd">>]},visible,{advise,[0,2,normal]},visible,
             {allocate,[0,4]}, {ipread,[0,32]}, {internal,[]}, {sendfile,[]},
             {close,[]},delete]},
        {callbacks,[mode,init,postpone,unrelated,ignore_cast,unauthorized,terminate]},
        {large,[{open,[raw,binary,write,{delayed_write,8192,60000}]},
             {write,[binary:copy(<<1,2,3>>,1000)]},visible,
             {write,[[binary:copy(<<0>>,511),[1,2,3]]]},visible,
             {sync,[]},visible,{close,[]},delete]},
        {read_only,[{open,[raw,binary,write,Delay]},{close,[]},
             {open,[raw,binary,read,Delay]}, {write,["a"]}, visible,
             {sync,[]}, {write,["b"]}, {close,[]}, visible,delete]}
    ].

observe(Op) ->
    try run(Op)
    catch Class:Reason -> {exception,Class,Reason}
    end.

run({open,Modes}) ->
    erase(fd),
    case file:open(?F,Modes) of
        {ok,Fd} -> put(fd,Fd),{ok,descriptor(Fd)};
        Other -> Other
    end;
run(visible) -> file:read_file(?F);
run(delete) -> file:delete(?F);
run({await,Bytes}) -> await(Bytes,200);
run({read_info,[]}) ->
    case file:read_file_info(get(fd)) of
        {ok,Info} -> {ok,element(2,Info)};
        Error -> Error
    end;
run({ipread,Args}) -> apply(?M,ipread_s32bu_p32bu,[get(fd)|Args]);
run({internal,[]}) -> ?M:internal_get_nif_resource(get(fd));
run({sendfile,[]}) -> ?M:sendfile(get(fd),undefined,0,0,0,[],[],[]);
run({Name,Args}) -> apply(file,Name,[get(fd)|Args]);
run(mode) -> ?M:callback_mode();
run(init) ->
    {ok,opening,Data} = ?M:init({self(),token,[delayed_write,{delayed_write,10,40},{delayed_write,20,30}]}),
    #{timer:=none, pid:=Pid, owner:=Owner, monitor:=Ref, secret:=token,
      delay_size:=Size, delay_time:=Time, buffer:=Buffer} = Data,
    {Pid=:=self(),Owner=:=self(),is_reference(Ref),Size,Time,prim_buffer:size(Buffer),maps:size(Data)};
run(postpone) -> ?M:opening({call,from},{'$open',other,?F,[]},#{secret=>token});
run(unrelated) -> ?M:opened(info,{'$timed_out',other},#{secret=>token});
run(ignore_cast) -> ?M:opened(cast,other,#{});
run(unauthorized) -> ?M:opened({call,{other,tag}},[close],#{owner=>self()});
run(terminate) -> ?M:terminate(normal,opened,#{}).

descriptor(Fd) when is_pid(Fd) -> process;
descriptor({file_descriptor,raw_file_io_list,Child}) -> {list,descriptor(Child)};
descriptor({file_descriptor,?M,Data}) ->
    #{owner:=Owner,buffer:=Buffer,delay_size:=Size,pid:=Pid}=Data,
    {raw,Owner=:=self(),is_reference(Buffer),Size,is_process_alive(Pid),lists:sort(maps:keys(Data))}.

await(Bytes,0) -> error({flush_timeout,Bytes});
await(Bytes,N) ->
    case file:read_file(?F) of
        {ok,Bytes} -> ok;
        _ -> receive after 10 -> await(Bytes,N-1) end
    end.
