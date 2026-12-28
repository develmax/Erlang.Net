#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% SPDX-License-Identifier: Apache-2.0
%% OTP-29.2.1 erts/preloaded/src/init.erl. Only the private copy is compiled.
%% The running initializer is queried through its ordinary public APIs.
-mode(compile).
-define(PRIVATE,initial_arguments_reference).

main([]) ->
    {ok,Version}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(Version)),
    {ok,[]}=file:list_dir("."),
    Pid=whereis(init),
    true=is_pid(Pid),
    true=is_list(init:get_plain_arguments()),
    Flags=init:get_arguments(),
    true=length(Flags)>0,
    lists:foreach(fun(K)->
                      Expected=[V || {Key,V}<-Flags, Key=:=K],
                      {ok,Expected}=init:get_argument(K)
                  end,lists:usort([Key || {Key,_}<-Flags])),
    error=init:get_argument(absent_embedded_option),
    false=code:is_loaded(?PRIVATE),
    Dir=filename:dirname(escript:script_name()),
    Source=filename:join([Dir,"..","..","..","src","Otp","Original","Foundation",
                          "Erlang.Otp.Erts.Beam","Otp","src","init.erl"]),
    {ok,Forms}=epp:parse_file(Source,[],[]),
    []=[E || {error,_}=E<-Forms],
    []=[A || {attribute,_,Name,_}=A<-Forms, Name=:=on_load orelse Name=:=nifs],
    Export={attribute,1,export,[{embedded_request,1}]},
    {ok,Tokens,_}=erl_scan:string(
        "embedded_request(Request) -> "
        "do_handle_msg({self(),Request},#state{}), "
        "receive {init,Reply} -> Reply after 2000 -> error(no_reply) end."),
    {ok,Wrapper}=erl_parse:parse_form(Tokens),
    Private=lists:flatmap(
        fun({attribute,L,module,init})->[{attribute,L,module,?PRIVATE}, Export];
           ({eof,_}=Eof)->[Wrapper,Eof];
           (Form)->[Form]
        end,Forms),
    Functions=fun(Fs)->[F || {function,_,_,_,_}=F<-Fs] end,
    true=Functions(Private)=:=Functions(Forms)++[Wrapper],
    {ok,?PRIVATE,Code}=compile:forms(Private,[binary,report_errors]),
    {module,?PRIVATE}=code:load_binary(?PRIVATE,Source,Code),
    Requests=[{get_argument,absent_embedded_option},get_arguments,get_plain_arguments,
              {get_argument,home},{get_argument,root},{get_argument,[]},
              get_plain_arguments,get_arguments,{get_argument,absent_embedded_option}],
    Rows=[{R,?PRIVATE:embedded_request(R)} || R<-Requests],
    Pid=whereis(init),
    Flags=init:get_arguments(),
    Bytes=term_to_binary(Rows,[deterministic,{minor_version,2}]),
    ok=file:write_file("init_embedded_arguments.etf",Bytes,[exclusive]),
    io:format("~p intact functions, one private wrapper, ~p empty-state requests, ~p bytes~n",
              [length(Functions(Forms)),length(Rows),byte_size(Bytes)]).
