#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([D]) ->
    {module,gc_cost}=code:load_abs(filename:join(D,"gc_cost")),
    Rows = [{K,gc_cost:run(K)} || Op <- [major,minor,self],
        N <- [0,1,2,3,4,5,8,9,10,15,20,23,30,39,40,41,42,43,44,45,46,47,48,50,55,70,80,90,100,120,150,192,200,255,300,512,1000],
        K <- [{Op,N}]],
    lists:foreach(fun(R)->io:format("~0p~n",[R]) end,Rows),
    file:write_file(filename:join(D,"gc_cost.etf"),term_to_binary(Rows)).
