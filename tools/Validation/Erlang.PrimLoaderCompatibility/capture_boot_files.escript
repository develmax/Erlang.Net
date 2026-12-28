#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% SPDX-License-Identifier: Apache-2.0
%% Work only in an empty private directory. The module comes from this OTP installation.
-mode(compile).

main([]) ->
    {win32,_}=os:type(),
    {ok,Version}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(Version)),
    {ok,[]}=file:list_dir("."),
    {ok,Path}=file:get_cwd(),
    Start=init:fetch_loaded(),
    Choice=init:code_path_choice(),
    ServerPath=filename:join([code:root_dir(),"lib","kernel-11.0.6","ebin","code_server.beam"]),
    {file,ServerPath}=code:is_loaded(code_server),
    ServerPath=code:which(code_server),
    Loaded=code:ensure_modules_loaded([code_server,code,erlang]),
    Missing=missing_synthetic_loader_probe_2750,
    Old=code:is_loaded(dict),
    false=Old,
    Source=filename:join([code:root_dir(),"lib","stdlib-8.1.3","ebin","dict.beam"]),
    Target=filename:join(Path,"dict.beam"),
    {ok,Image}=file:read_file(Source),
    ok=file:write_file(Target,Image,[exclusive]),
    true=code:add_patha(Path),
    Absent=code:ensure_modules_loaded([Missing,Missing]),
    Ready=code:ensure_modules_loaded([dict,dict]),
    {file,Target}=code:is_loaded(dict),
    Target=code:which(dict),
    Again=code:ensure_modules_loaded([dict]),
    Result={Start,Choice,Loaded,Old,Absent,Ready,dict:new(),Again},
    Packet=term_to_binary(Result,[{minor_version,2}]),
    ok=file:write_file("boot_file_contract.etf",Packet,[exclusive]),
    io:format("~p~n~p bytes~n",[Result,byte_size(Packet)]).
