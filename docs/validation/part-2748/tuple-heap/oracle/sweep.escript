#!/usr/bin/env escript
-mode(compile).
main([Dir,Out,Selector,Start,End]) ->
    {ok,V} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(V),
    {module,tuple_heap} = code:load_abs(filename:join(Dir,"tuple_heap")),
    F=list_to_existing_atom(Selector),
    true = lists:member(F,[repeat,packed,again,snapshot,swept,nested,shared,filled,reclaimed,released]),
    Rows = [one(F,N,S,K) || N <- lists:seq(list_to_integer(Start),list_to_integer(End)),
             S <- [374,375,376,379,465,466,500,501,608,609,610,612,731,900,2048], K <- [true,false]],
    ok=file:write_file(Out,term_to_binary(Rows),[exclusive]),
    io:format("OTP ~s rows=~p~n",[string:trim(V),length(Rows)]).

one(F,N,S,K) ->
    Max=#{size=>S,kill=>K,error_logger=>false},
    Opts=[monitor,{min_heap_size,233},{max_heap_size,Max}],
    {P,M}=spawn_opt(tuple_heap,F,[self(),N],Opts),
    State=receive
      ready ->
        Stats=waiting(P,2000),
        P!check,
        receive
          done -> receive {'DOWN',M,process,P,normal}->Stats after 5000 -> error(no_down) end;
          {'DOWN',M,process,P,Why} -> {after_ready,Why}
        after 5000 -> error(no_done) end;
      {'DOWN',M,process,P,Why} -> Why
    after 10000 -> error(no_result) end,
    io:format("~p ~p ~p ~p ~p~n",[F,N,S,K,State]),
    {F,N,S,K,Opts,State}.
waiting(_,0) -> error(no_wait);
waiting(P,N) ->
    case process_info(P,[status,heap_size,total_heap_size,stack_size]) of
        [{status,waiting},{heap_size,H},{total_heap_size,T},{stack_size,S}] -> {H,T,S};
        undefined -> no_process;
        _ -> receive after 1 -> waiting(P,N-1) end
    end.
