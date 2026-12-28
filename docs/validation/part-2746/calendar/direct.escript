#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Source, Out]) ->
    ok = logger:set_primary_config(level, emergency),
    Lists = [read(filename:join(Source, Name)) ||
        Name <- ["calendar_contract.etf", "calendar_local.etf"]],
    Rows = [{F,A,direct(F,A,Observation)} || {F,A,Observation} <- lists:append(Lists)],
    io:format("~p direct rows, ~p exceptions~n",
              [length(Rows), length([yes || {_,_,{error,_,_}} <- Rows])]),
    ok = file:write_file(Out, term_to_binary(Rows), [exclusive]).

read(Path) ->
    {ok,Data} = file:read_file(Path),
    binary_to_term(Data).

%% Direct managed calls have no observer on the Erlang stack. For errors,
%% run the actual calendar MFA as an OTP process entry point and retain its
%% complete exit stack, without deleting frames from the worker observations.
direct(F, A, {error,Reason,_}) ->
    {Pid,Ref} = spawn_monitor(calendar,F,A),
    receive
        {'DOWN',Ref,process,Pid,{Reason,[_|_] = Stack}} -> {error,Reason,Stack};
        {'DOWN',Ref,process,Pid,Other} -> error({unexpected_exit,F,A,Other})
    after 10000 ->
        error({timeout,F,A})
    end;
direct(F, A, {ok,Value}) ->
    Value = apply(calendar,F,A),
    {ok,Value}.
