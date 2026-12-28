#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).

main([Output]) ->
    "29" = erlang:system_info(otp_release),
    {ok,[]} = file:list_dir("."),
    ok = file:write_file("owner",<<"abc">>,[exclusive]),
    Data=[{Kind,Reason,lifecycle(Kind,Reason)} || Kind <- [raw,server], Reason <- [normal,kill]],
    io:format("~0p~n",[Data]),
    ok = file:write_file(Output,term_to_binary(Data,[deterministic]),[exclusive]).

lifecycle(Kind,Reason) ->
    Parent=self(),
    Modes=case Kind of raw -> [read,raw,binary]; server -> [read,binary] end,
    {Pid,Ref}=spawn_monitor(fun() ->
        {ok,F}=file:open("owner",Modes),
        Parent ! {self(),F},
        receive done -> ok end
    end),
    File=receive {Pid,D} -> D after 5000 -> error(open) end,
    Monitor=case Kind of server -> monitor(process,File); raw -> undefined end,
    true=erlang:garbage_collect(Pid),
    case Kind of server -> true=erlang:garbage_collect(File); raw -> ok end,
    true=erlang:garbage_collect(),
    Before=observe(File),
    case Reason of normal -> Pid ! done; kill -> exit(Pid,kill) end,
    Exited=receive {'DOWN',Ref,process,Pid,R} -> R after 5000 -> error(down) end,
    FExited=case Kind of
        server -> receive {'DOWN',Monitor,process,File,R2} -> R2 after 5000 -> error(file_down) end;
        raw -> undefined
    end,
    {Before,Exited,FExited,observe(File),call(close,[File])}.

observe(F) ->
    {call(read,[F,1]),call(position,[F,cur]),info(call(read_file_info,[F]))}.

call(F,A) ->
    try apply(file,F,A) catch C:R -> {exception,C,R} end.

info({ok,T}) -> {ok,element(2,T)};
info(Other) -> Other.
