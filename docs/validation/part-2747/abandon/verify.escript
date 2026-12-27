#!/usr/bin/env escript
-mode(compile).

main([Expected,Actual,Label]) ->
    {ok,Oracle}=file:read_file(Expected),
    {ok,Observed}=file:read_file(Actual),
    Rows=binary_to_term(Oracle),
    Rows=binary_to_term(Observed),
    60=length(Rows),
    60=length(lists:usort([Case||{Case,_}<-Rows])),
    60=length([ok || {_,{false,false,_,false,_,_,_,_,false}} <- Rows]),
    50=length([ok || {_,{_,_,true,_,_,_,_,_,_}} <- Rows]),
    5=length([ok || {{_,alias},{_,_,_,_,true,_,_,_,_}} <- Rows]),
    10=length([ok || {_,{_,_,_,_,_,none,suppressed,_,_}} <- Rows]),
    50=length([ok || {_,{_,_,_,_,_,_,ordinary,_,_}} <- Rows]),
    15=length([ok || {_,{_,_,_,_,_,_,_,true,_}} <- Rows]),
    io:format("ok ~s exact=~B~n",[Label,length(Rows)]).
