#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

-include("calendar_cases.hrl").

main([Directory]) ->
    Root = code:root_dir(),
    {ok, Version} = file:read_file(filename:join([Root,"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    File = filename:join(["tests","Erlang.Tests","Resources","Beam","calendar_contract_probe.erl"]),
    {ok,calendar_contract_probe,Image} = compile:file(File,[deterministic,binary,report]),
    {module,calendar_contract_probe} = code:load_binary(calendar_contract_probe,File,Image),
    ok = file:write_file(filename:join(Directory,"calendar_contract_probe.beam"),Image,[exclusive]),
    Stable = calendar_cases(),
    Local = calendar_local_cases(),
    Exports = lists:sort([{F,A} || {F,A} <- calendar:module_info(exports), F =/= module_info]),
    Exports = lists:usort([{F,length(A)} || {calendar,F,A} <- Stable ++ Local]
                         ++ [{F,0} || F <- [iso_week_number,universal_time,local_time]]),
    save(Directory, "calendar_contract.etf", Stable),
    save(Directory, "calendar_local.etf", Local).

save(Directory, Name, Cases) ->
    Rows = [{F,A,observe(F,A)} || {calendar,F,A} <- Cases],
    Data = term_to_binary(Rows),
    Errors = length([ok || {_,_,{_,_,_}} <- Rows]),
    io:format("~s ~p rows, ~p errors, ~p bytes~n", [Name,length(Rows),Errors,byte_size(Data)]),
    ok = file:write_file(filename:join(Directory,Name),Data,[exclusive]).

observe(F,A) ->
    {Pid,Ref} = spawn_monitor(calendar_contract_probe,worker,[self(),F,A]),
    receive
        {'DOWN',Ref,process,Pid,Reason} -> error({failed,F,A,Reason});
        Value ->
            receive
                {'DOWN',Ref,process,Pid,normal} -> Value
            after 10000 -> error({no_exit,F,A})
            end
    after 10000 -> error({no_response,F,A})
    end.
