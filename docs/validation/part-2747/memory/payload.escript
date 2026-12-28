#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).
main([Dir]) ->
    {module,exception_values}=code:load_abs(filename:join(Dir,"exception_values")),
    Keys=[{F,N,D} || F <- [flag,abs_call,triple,ref_call,error_call,error_args,error_nonlist,error_three,error_info,error_badopt,error_improper,
                           throw_call,exit_call,match,map,head,rethrow],
                       N <- [0,3,10],D <- [0,1,2,8,16,32]],
    Data = [{K,exception_values:run(K)} || K <- Keys],
    lists:foreach(fun(R)-> io:format("~0p~n",[R]) end,Data),
    ok=file:write_file(filename:join(Dir,"exception_values.etf"),term_to_binary(Data)).
