#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 +A 1
-mode(compile).

main([Output]) ->
    "29" = erlang:system_info(otp_release),
    {ok, Vs} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Vs),
    true = erlang:function_exported(prim_file,write_file,2),
    false = erlang:function_exported(prim_file,write_file,3),
    true = erlang:function_exported(file,write_file,3),
    Levels = [emergency,alert,critical,error,warning,notice,info,debug],
    Extended = [none,all|Levels],
    Checks = Extended ++ [invalid,0,{},#{},<<"info">>,[]],
    Events = [#{level=>L, msg=>{string,"preserved"}, meta=>#{domain=>[otp]}} || L <- Extended],
    Filters = [{A,Op,L} || A <- [log,stop], Op <- [neq,eq,lt,gt,lteq,gteq], L <- Levels],
    Errors = [{#{level=>info},X} || X <- [invalid,{}, {noop,eq,info},{log,wrong,debug},
        {stop,neq,none},{log,eq,all},{log,eq,[]},{log,eq,{}},{stop,lt,42}]]
        ++ [{Event,{log,eq,info}} || Event <- [#{},event,#{level=>invalid},#{level=>[]},
            #{level=>42},#{level=>{}}]],
    Rows = [run(logger,compare_levels,L,R) || L <- Checks, R <- Checks]
        ++ [run(logger_filters,level,E,F) || E <- Events,F <- Filters]
        ++ [run(logger_filters,level,E,F) || {E,F} <- Errors],
    Bin = term_to_binary(Rows,[deterministic]),
    ok = file:write_file(Output,Bin,[raw]),
    {ok,Bin} = prim_file:read_file(Output),
    io:format("~B calls with ~B exceptions, ~B bytes~n",
              [length(Rows),length([1 || {_,_,_,_,{error,_,_}} <- Rows]),byte_size(Bin)]).

run(M,F,A,B) ->
    Result = try M:F(A,B) of
        Value -> {ok,Value}
    catch
        Class:Reason:Stack ->
            Frames = lists:takewhile(fun({Mod,_,_,_}) -> Mod == logger orelse Mod == logger_filters end, Stack),
            [_|_] = Frames,
            {Class,Reason,Frames}
    end,
    {M,F,A,B,Result}.
