#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([D]) ->
    {module,receive_cost}=code:load_abs(filename:join(D,"receive_cost")),
    Cases=[{remote,K} || K<-[empty,message,enabled,hidden,visible]] ++
          [{new,Op,N} || Op<-[mfa,enabled,disabled,callback],N<-[0,1,37,1998,2000,3995,3999,4000]] ++
          [{scan,N,Hit} || Hit<-[yes,no],N<-[0,1,2,5,20,100]] ++
          [{self,N,Fields} || N<-[0,1,4,8,20],Fields<-[[],[reductions,reductions],messages,
                  dictionary,memory,total_heap_size,magic_ref,[{dictionary,1},{dictionary,1}],
                  [messages,dictionary,memory,total_heap_size,magic_ref,magic_ref]]],
    Rows = [{K,receive_cost:sample(K)} || K<-Cases],
    lists:foreach(fun(R)->io:format("~0p~n",[R]) end,Rows),
    file:write_file(filename:join(D,"receive_cost.etf"),term_to_binary(Rows)).
