#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
-define(F,"relative.bin").

main([Target]) ->
    {error,enoent} = file:read_link_info(?F),
    ok = file:write_file(?F,<<"abcde">>,[exclusive]),
    Marks = [cur,{cur,0},{cur,1},{cur,-1},{cur,1.5},{cur,0.0},{cur,bad},{cur,[]},{cur,{bad}},
             {cur,1 bsl 80},{cur,-(1 bsl 80)},{bad,0},{bad,1 bsl 80},{bof,bad},
             {eof,[]},1.5,1 bsl 70],
    Modes = [[binary,read],[read],[raw,binary,read],[raw,binary,read,{read_ahead,6}]],
    Cases = [observe(Options,Mark) || Options <- Modes, Mark <- Marks],
    ok = file:delete(?F),
    ok = file:write_file(Target,term_to_binary(Cases,[deterministic]),[exclusive]),
    io:format("~p requests~n",[length(Cases)]).

observe(Modes,Mark) ->
    {ok,Fd} = file:open(?F,Modes),
    {ok,_} = file:read(Fd,2),
    Result = try file:position(Fd,Mark) catch C:R -> {exception,C,R} end,
    State = case is_pid(Fd) of
        true -> is_process_alive(Fd);
        false -> raw
    end,
    {Modes,Mark,Result,State,file:position(Fd,cur),file:close(Fd)}.
