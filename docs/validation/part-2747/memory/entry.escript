#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([D]) ->
    {module,entry_roots}=code:load_abs(filename:join(D,"entry_roots")),
    V={payload,lists:seq(1,20),{nested,42}},
    Vs=[{accepted,3},{accepted,0},V,#{data=>V},binary:copy(<<10,20,30>>,128)],
    Cases=[{Op,X} || Op<-[head,remote,after_collect,explicit,explicit_args,saved,nested,fail,alias], X<-Vs]
        ++ [{binary,X} || X<-[<<1,2>>,<<0,0,1>>,<<0,0,0,0,42,5>>,<<0>>,<<>>,V]],
    Rows=[{K,entry_roots:run(K)} || K<-Cases],
    lists:foreach(fun(R) -> io:format("~0p~n",[R]) end,Rows),
    file:write_file(filename:join(D,"entry_roots.etf"),term_to_binary(Rows)).
