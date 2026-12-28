#!/usr/bin/env escript
%%! +S 2:2 -pa .
-mode(compile).
main(_) ->
    "29" = erlang:system_info(otp_release),
    Rows = [suite(M) || M <- [digraph_SUITE,digraph_utils_SUITE]],
    io:format("~p~n", [Rows]),
    file:write_file("suite.etf", term_to_binary(Rows), [exclusive]).

suite(M) ->
    [] = Init = M:init_per_suite([]),
    Rows = lists:append([entry(M,Case,Init) || Case <- M:all()]),
    ok = M:end_per_suite(Init),
    {M,Rows}.

entry(M, {group,Group}, Config) ->
    {Group,[],Cases} = lists:keyfind(Group,1,M:groups()),
    Config = M:init_per_group(Group, Config),
    Rows = [test(M,Case,Config) || Case <- Cases],
    Config = M:end_per_group(Group, Config),
    [{Group,Rows}];
entry(M, Case, Config) ->
    [test(M,Case,Config)].

test(M,Case,Config) ->
    Parent = self(),
    {Pid,Ref} = spawn_monitor(fun()-> Parent ! {self(),apply(M,Case,[Config])} end),
    receive
        {Pid,Value} ->
            receive {'DOWN',Ref,process,Pid,normal} -> {Case,Value} after 10000 -> error(no_down) end;
        {'DOWN',Ref,process,Pid,Reason} -> error({failed,M,Case,Reason})
    after 30000 -> error({timeout,M,Case})
    end.
