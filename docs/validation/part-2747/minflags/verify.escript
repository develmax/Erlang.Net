#!/usr/bin/env escript
-mode(compile).

main([Oracle, Actual, Profile]) ->
    {ok, Expected} = file:read_file(Oracle),
    {ok, Observed} = file:read_file(Actual),
    {A,B,C,Errors,Peaks} = binary_to_term(Expected),
    {A,B,C,Errors,Peaks} = binary_to_term(Observed),
    Steps = length(A)+length(B)+length(C),
    12 = length([badarg || {_,_,{error,badarg,[{erlang,process_flag,[_,_],_}]}} <- Errors]),
    [{3000,killed},{8000,normal}] = Peaks,
    true = lists:any(fun({minor,true,{_,_,_,_,_,0,512,14}}) -> true; (_) -> false end, A),
    true = lists:any(fun({major,true,{233,46422,233,159093,159093,512,0,0}}) -> true; (_) -> false end, A),
    io:format("ok ~s exact=~B~n",[Profile, Steps+length(Errors)+length(Peaks)]).
