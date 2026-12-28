#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% Run from a fresh working folder. No filesystem object outside it is used.
-mode(compile).
-include_lib("kernel/include/file.hrl").

main([]) ->
    ok=file:make_dir("dir"),
    Rows=[check(Name,Raw,Time)||Name<-["dir","dir/"],Raw<-[[],[raw]],Time<-[1700000000,1722222222]],
    io:format("~p~n",[Rows]),
    ok=file:write_file("directory_times.etf",term_to_binary(Rows,[{minor_version,2}]),[exclusive]).

check(Name,Raw,Time) ->
    Options=[{time,posix}|Raw],
    Record=#file_info{atime=Time-2,mtime=Time,ctime=Time-4},
    ok=file:write_file_info(Name,Record,Options),
    {ok,#file_info{type=directory,mtime=Time}}=file:read_file_info(Name,Options),
    Missing=file:write_file_info("not-there",Record,Options),
    {Name,Options,Record,{ok,directory,Time,Missing}}.
