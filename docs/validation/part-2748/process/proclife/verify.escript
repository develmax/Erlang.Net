#!/usr/bin/env escript
-mode(compile).

main([Expected,Actual,Label]) ->
    {ok,Oracle}=file:read_file(Expected),
    {ok,Observed}=file:read_file(Actual),
    Rows=binary_to_term(Oracle),
    Rows=binary_to_term(Observed),
    323=length(Rows),
    323=length(lists:usort([Case||{Case,_}<-Rows])),
    30=length([ok || {_,{ready,accepted,{active,_,_},_}} <- Rows]),
    105=length([ok || {_,{ready,{rejected,_},closed,_}} <- Rows]),
    84=length([ok || {_,{ready,{error,_},closed,_}} <- Rows]),
    24=length([ok || {_,{ready,{error,timeout},closed,_}} <- Rows]),
    2=length([ok || {_,{ready,ok}} <- Rows]),
    60=length([ok || {_,{exception,error,timeout_value,
        [{proc_lib,_,2,[{file,"proc_lib.erl"},{line,_}]}],{active,_,true},{_,normal}}} <- Rows]),
    10=length([ok || {_,{exception,error,function_clause,
        [{proc_lib,_,_,[{file,"proc_lib.erl"},{line,_}]}]}} <- Rows]),
    6=length([ok || {_,{exception,error,{badmatch,_},_}} <- Rows]),
    14=length([ok || {_,{exception,error,badarg,[{erlang,send,_,_}|_]}} <- Rows]),
    12=length([ok || {{_,_,direct,_,_},{exception,_,_,_}} <- Rows]),
    io:format("ok ~s exact=~B~n",[Label,length(Rows)]).
