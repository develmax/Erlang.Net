#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([D]) ->
    {module,stack_case}=code:load_abs(filename:join(D,"stack_case")),
    Cases=[dump,sensitive,invalid,false,true,{trace,true},{trace,false}],
    Rows=[{K,stack_case:contract(K)} || K<-Cases],
    lists:foreach(fun(R)->io:format("~0p~n",[R]) end,Rows),
    file:write_file(filename:join(D,"stack_case.etf"),term_to_binary(Rows)).
