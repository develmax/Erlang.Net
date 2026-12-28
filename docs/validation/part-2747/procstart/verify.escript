#!/usr/bin/env escript
-mode(compile).

main([Expected,Actual,Label]) ->
    {ok,Oracle}=file:read_file(Expected),
    {ok,Observed}=file:read_file(Actual),
    Rows=binary_to_term(Oracle),
    Rows=binary_to_term(Observed),
    906=length(Rows),
    906=length(lists:usort([Case||{Case,_}<-Rows])),
    514=length([ok || {_,R} <- Rows,element(1,R)=:=ready]),
    341=length([ok || {_,{exception,error,badarg,[_|_]}} <- Rows]),
    48=length([ok || {_,{exception,error,function_clause,
                      [{proc_lib,_,original_arguments,[{file,"proc_lib.erl"},{line,_}]}]}} <- Rows]),
    3=length([ok || {_,{exception,error,{case_clause,{monitor,[],extra}},
                     [{proc_lib,_,5,[{file,"proc_lib.erl"},{line,_}]}]}} <- Rows]),
    io:format("ok ~s exact=~B~n",[Label,length(Rows)]).
