#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([D]) ->
    {module,red_case} = code:load_abs(filename:join(D,"red_case")),
    Ops=[simple,rec,inc,external,guard,native,info,ignored,send,matched,timeout,closure],
    Cases=[straight,arithmetic,straight_put,straight_pid,straight_send,straight_receive] ++
        [{Op,N} || Op<-Ops, N<-[0,1,2,4,10,20]],
    Parent=self(),
    Rows = [begin
        {P,M}=spawn_monitor(fun()-> Parent!{self(),red_case:run(K)} end),
        receive
            {P,V} -> receive {'DOWN',M,process,P,normal} -> {K,V} end;
            {'DOWN',M,process,P,R} -> exit(R)
        after 30000 -> exit(missing) end
    end || K<-Cases],
    lists:foreach(fun(R)->io:format("~0p~n",[R]) end,Rows),
    file:write_file(filename:join(D,"red_case.etf"),term_to_binary(Rows)).
