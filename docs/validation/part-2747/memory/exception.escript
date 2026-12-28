#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).
main([Dir]) ->
    {module,exception_heap}=code:load_abs(filename:join(Dir,"exception_heap")),
    Keys=[{F,N,D} || F <- [eq,flag,abs_call,error_call,throw_call,exit_call,element_call,ref_call,triple],
                      N <- [1,3,6,8,9,15,17,25],D <- [0,1,2,8,16,32,64]] ++ [{F,1,D} || F <- [build,rethrow], D <- [0,1,2,8,16,32,64]],
    Data = [{K,exception_heap:run(K)} || K <- Keys],
    lists:foreach(fun(R)-> io:format("~0p~n",[R]) end,Data),
    ok=file:write_file(filename:join(Dir,"exception_heap.etf"),term_to_binary(Data)).
