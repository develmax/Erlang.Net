#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([D]) ->
    {module,slice_cost}=code:load_abs(filename:join(D,"slice_cost")),
    Rows = [{K,slice_cost:run(K)} || Op <- [entry,return,light,send,heavy,store,double,sensitive],
        N <- [0,1,10,1999,2000,2001,3992,3993,3994,3995,3996,3997,3998,3999,4000,4001,8192],
        K <- [{Op,N}]],
    lists:foreach(fun(R)->io:format("~0p~n",[R]) end,Rows),
    file:write_file(filename:join(D,"slice_cost.etf"),term_to_binary(Rows)).
