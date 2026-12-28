#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 +A 1
-mode(compile).

main([Source, Out]) ->
    {ok, Vs} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Vs),
    {ok, Text} = file:read_file(Source),
    {match, Atoms} = re:run(Text, <<"^message_1\\(([a-z][a-z0-9_]*)\\) ->">>,
                            [multiline,global,{capture,[1],binary}]),
    143 = length(Atoms),
    Posix = lists:usort([binary_to_atom(A) || [A] <- Atoms]),
    143 = length(Posix),
    Reasons = Posix ++ [badarg,system_limit,terminated,not_an_errno,'','\x{3bb}','\x{1f680}'],
    Invalid = [42,-1,0.5,{},[],[enoent],<<"enoent">>,#{},<<2:3>>],
    Locations = [{2,file,undefined_script},
                 {{2,4},file,{error,badarg,[]}},
                 {5,file,{enoent,[{file,open,2}]}},
                 {1,file,enoent},
                 {7,file,badarg},
                 {123,file,{error,{badmatch,{error,eacces}},[{foo,bar,1,[]}]}}],
    Rows = [observe(M,F,Value) || {M,F} <- [{erl_posix_msg,message},{file,format_error}],
                                  Value <- Reasons ++ Invalid]
        ++ [observe(file,format_error,Value) || Value <- Locations],
    ok = file:write_file(Out,term_to_binary(Rows,[deterministic]),[exclusive]),
    Errors = [Obs || {_,_,_,{error,_,_}=Obs} <- Rows],
    io:format("~B calls with ~B errors~n~p~n",[length(Rows),length(Errors),hd(Errors)]).

observe(M,F,Value) ->
    Outcome = try M:F(Value) of
        V -> {ok,V}
    catch
        C:R:S ->
            Frames = lists:takewhile(fun({Mod,_,_,_}) ->
                lists:member(Mod,[file,erl_posix_msg,erlang])
            end,S),
            [_|_] = Frames,
            {C,R,Frames}
    end,
    {M,F,Value,Outcome}.
